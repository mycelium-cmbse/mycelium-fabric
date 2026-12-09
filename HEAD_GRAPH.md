# The head graph

The **head graph** is the live state of each branch: one row per element at `Branch.head`
(Systems Modeling API and Services 1.0 §7.1.2), with the ownership and references between them. It lets
PostgreSQL compute deletions and serve reads at the head without folding history, so concurrent users
never have their changes rejected.

## What it is

- Schema `fabric`, script `Mycelium.Fabric.ConcurrentServer/Persistence/Sql/Schema/fabric_head_graph.sql`, applied after
  the `SysML2.NET.Dal` scripts. Until version 1 it is edited in place: a development database is dropped and recreated.
- `fabric.head_element`: identity, current version, owner, whether it is a relationship.
- `fabric.head_reference`: stored non-composite references, flagged when they are a relationship end.
- Nothing derived is stored, nor anything a derived property redefines.
- The owner is `owningRelatedElement` for a relationship, `owningRelationship` otherwise; the row records whether its
  owner is its `owningRelationship`, which an `ownedRelatedElement` takes along when deleted (API §7.2.3). A relationship
  with both owners records its `owningRelationship` as an end row flagged the same way, so it goes with either owner
  and takes its `owningRelationship` along.
- What each metaclass stores, owns and derives comes from the reference extensions generated in `SysML2.NET.Extensions`.
- One partition per branch. Foreign keys exist only inside a partition; there is no key into `sysml2`.
- It is a **projection**: the `sysml2` history stays the system of record, and a head can always be rebuilt from it.

## A commit

1. `fabric.begin_head_change` locks the branch row: commits on one branch run one after another
   (milliseconds each). No element is ever locked for editing.
2. The previous state the change needs is read before the first head write.
3. The change is applied to the head. PostgreSQL cascades deletions (§7.2.3), and triggers record what changed:
   - the owned closure of a deleted element;
   - its owning relationship;
   - every relationship with a deleted stored end;
   - new versions of the survivors that lost an owned relationship or a reference.
4. A connector or an association whose derived end related deleted data is deleted, and its cascade recorded, until none
   is left (`Connector::relatedFeature`, `Association::relatedType`). Its ends are computed from the stored DTOs as they
   stood before the deletions, owned and inherited ends and types through typing features included, for the relationships
   an end could reach through a `ReferenceSubsetting` or a `FeatureTyping` the cascade deleted.
5. **Update wins**: data a stale change depends on is restored from its last live version. A deletion of data
   already deleted is a no-op that stays out of the commit (§7.1.2).
6. Owner lists are reconciled, never applied as sent: the client's order is kept, and children added
   concurrently are kept.
7. Effects and validation run. The versions are written, the head points at them, and the branch head moves.
   When nothing is left to record, no commit is written and the current head is returned.

## Reads

At a branch head, reads go through the head graph by index. At any other commit (tags, history) they fold
the commit graph (`sysml2.resolve_commit_state`). The branch is read first and passed as a parameter, and the read
checks again, in its own snapshot, that the branch still has that head.

## Branches

- **Create**: the source head is copied from one snapshot, without locking it. The commits after the
  requested commit are rewound on the copy, and the copy is attached. It is rebuilt from history only when
  no live branch is at or after that commit.
- **Delete**: the branch is only marked deleted (`Branch.deleted`). No head read uses it, and
  `Mycelium.Fabric.ConcurrentServer/Hosting/HeadPartitionReclaimer.cs` detaches and drops its partitions in
  the background.

## Invariants

- The head of a branch equals the fold of the history at its head commit.
- Every live branch has a head graph, created with the branch; a missing one is an error.
- Every head read requires a live branch.
- Every statement names its branch as a constant or works on its partitions by name, so a change or a read locks
  the partitions of no other branch.
- `SetVersionsAsync` is the last head mutation of a commit.
