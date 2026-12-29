# The head graph

The **head graph** is the live state of each branch: one row per element at `Branch.head`
(Systems Modeling API and Services 1.0 §7.1.2), with the ownership and references between them. It lets
PostgreSQL compute deletions and serve reads at the head without folding history, so concurrent users
never have their changes rejected.

## What it is

- Schema `fabric`, script `Mycelium.Fabric.ConcurrentServer/Persistence/Sql/Schema/fabric_head_graph.sql`, applied after
  the `SysML2.NET.Dal` scripts. Until version 1 it is edited in place: a development database is dropped and recreated.
- `fabric.head_element`: identity, current version, metaclass, owner, whether it is a relationship, `Feature::isEnd`.
- `fabric.head_reference`: stored non-composite references, flagged when they are a relationship end.
- Nothing derived is stored, nor anything a derived property redefines; derived values are recomputed at runtime from the
  non-derived data.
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
4. What the cascade left incoherent is deleted in PostgreSQL (`fabric.cleanup_cascade`), on the post-change head, until a
   round deletes nothing. The bar is coherence, not KerML validity: an incomplete model is never a reason to delete. A rule
   fires only on rows the cascade removed, never on a deletion the client requested, so an end re-pointed within one commit
   survives. The capture keeps the owner, metaclass and `isEnd` of every deleted row and the deleted reference rows for it.
   - A live feature that owns a lost `FeatureChaining` is deleted (KerML §7.3.4.6: a chained feature means its chain).
   - A connector whose end owned a lost `ReferenceSubsetting`, or an association whose end owned a lost `FeatureTyping`, is
     deleted: the end lost what defined its derived related element (`Connector::relatedFeature`,
     `Association::relatedType`, API §7.2.3). Binary and n-ary connectors are treated alike.
   - A connector or association whose lost specialization or conjugation named a relationship deleted this way is deleted
     too, unless it owns as many live end features defined the same way as that relationship had ends (KerML
     `checkFeatureEndRedefinition`). A connector typed by an association is never reached.
   - Accepted gaps: an association end typed only by subsetting a non-end feature whose typing is deleted is not caught; an
     end typed by a class and its subclass is over-deleted when one is deleted; client edits that break coherence are not
     repaired; inheritance is judged by end count, not position, when implied redefinitions are absent.
5. **Update wins**: data a stale change depends on is restored from its last live version. A deletion of data
   already deleted is a no-op that stays out of the commit (§7.1.2). An owner that is data of another project, a used
   project included, can never be restored: `fabric.unsettled` tells it apart and the change fails with
   `change.ownership.foreign`.
6. Owner lists are reconciled, never applied as sent: the client's order is kept, and children added
   concurrently are kept. Each ownership (`ownedRelationship`/`owningRelatedElement`,
   `ownedRelatedElement`/`owningRelationship`) is reconciled on its own. Before the change is applied,
   `OwnershipCoherenceEffect` (`EffectPhase.Request`) moves under a requested owner the data its list names, and rejects
   with `change.ownership.disagreement` a request whose owners and owned data, both versioned, do not name each other.
   The server cannot tell a move from a list the client has not refreshed, so an out-of-date owner list moves back data
   moved elsewhere since, as an out-of-date version of the owned data does (update wins). Absence from a list still
   removes nothing.
7. Effects run. Ownership must then form trees rooted in namespaces (KerML §10.1): `fabric.ownership_cycles` walks the
   head upwards from every element the change creates or moves, through both ownerships, and a cycle fails the change
   with `change.ownership.cycle`. Validation follows; `RootNamespaceRule` refuses with `change.ownership.root` an element
   other than a namespace that the change creates or moves without owner. The versions are written, the head points at
   them, and the branch head moves.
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
