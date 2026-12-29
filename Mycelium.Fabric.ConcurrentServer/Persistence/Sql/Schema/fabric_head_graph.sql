-- Mycelium Fabric schema: the head graph, on top of the SysML2.NET.Dal schema.
--
-- The sysml2 schema stays the system of record for history (element_version and its subtype and link
-- tables, commit graph, checkpoints, resolvers). This script adds, in schema fabric:
--   1. the head graph: the live state of each branch, one partition per branch, with the foreign keys
--      that let PostgreSQL cascade a deletion (owned closure, references, relationship ends), declared
--      per partition so that a branch head can be detached and dropped without checking its rows;
--   2. the capture of what a cascade touched, for the versions the commit must record;
--   3. the functions the commit pipeline calls, among them the clean-up of what a cascade left
--      incoherent, and those that stage, rewind, attach and fill a branch head; a deleted branch's
--      head is detached and dropped by the service in the background.
-- The head graph is a projection of the history: no key ties it to the sysml2 tables, so creating or
-- dropping a branch head locks none of them; the service keeps it consistent with the branches and the
-- versions it writes. Only one object outside fabric is created: an index on sysml2.branch (head_commit_id).
-- Every statement names the branch it works on as a constant or as the partition itself: a partition the
-- planner cannot prune is locked, so a branch known only at run time would lock every branch.

CREATE SCHEMA fabric;

SET search_path = fabric, sysml2, public;

------------------------------------------------------------------------------------------------
-- 1. Head graph
------------------------------------------------------------------------------------------------

CREATE TABLE fabric.head_element (
    branch_id           uuid    NOT NULL,
    identity_id         uuid    NOT NULL,
    project_id          uuid    NOT NULL,
    version_id          uuid    NOT NULL,

    -- the metaclass, as sysml2.element_version.class_kind
    class_kind          smallint NOT NULL,

    -- the composite owner: owningRelatedElement of a relationship, owningRelationship otherwise
    owner_id            uuid    NULL,

    -- the owner is the owningRelationship: the element is an ownedRelatedElement of it, and takes it along when deleted
    is_owned_related_element boolean NOT NULL DEFAULT false,
    is_relationship     boolean NOT NULL,

    -- Feature::isEnd
    is_end              boolean NOT NULL DEFAULT false,

    PRIMARY KEY (branch_id, identity_id)
) PARTITION BY LIST (branch_id);

CREATE INDEX ix_head_element_owner ON fabric.head_element (branch_id, owner_id) WHERE owner_id IS NOT NULL;

-- Every stored non-composite reference between elements of the project. References into a used project
-- are left out: a pinned usedProjectCommit never loses data.
CREATE TABLE fabric.head_reference (
    branch_id           uuid    NOT NULL,
    source_id           uuid    NOT NULL,
    property            text    NOT NULL,
    ordinal             int     NOT NULL DEFAULT 0,
    target_id           uuid    NOT NULL,

    -- the property subsets Relationship::relatedElement: the relationship goes with its end (API §7.2.3)
    is_relationship_end boolean NOT NULL,

    -- the target is the owningRelationship of a relationship whose owner is its owningRelatedElement: as an
    -- ownedRelatedElement of the target, the relationship takes the target along when deleted
    is_owning_relationship boolean NOT NULL DEFAULT false,

    PRIMARY KEY (branch_id, source_id, property, ordinal)
) PARTITION BY LIST (branch_id);

CREATE INDEX ix_head_reference_target ON fabric.head_reference (branch_id, target_id);

-- Is this commit the head of a branch, and so is the state at it in a head graph?
CREATE INDEX ix_branch_head_commit ON sysml2.branch (head_commit_id);

-- The names of the two partitions that hold the head of a branch.
CREATE FUNCTION fabric.head_element_partition(p_branch_id uuid)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT 'head_element_' || replace(p_branch_id::text, '-', '');
$$;

CREATE FUNCTION fabric.head_reference_partition(p_branch_id uuid)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT 'head_reference_' || replace(p_branch_id::text, '-', '');
$$;

-- The head of an INSERT of every column into a head element partition, to be completed with its rows.
CREATE FUNCTION fabric.insert_head_elements(p_partition text)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT format('INSERT INTO fabric.%I (branch_id, identity_id, project_id, version_id, class_kind, owner_id, is_owned_related_element, is_relationship, is_end) ', p_partition);
$$;

------------------------------------------------------------------------------------------------
-- 2. Capture of the cascade
------------------------------------------------------------------------------------------------

-- The capture tables of the session, emptied at every commit; they are created by the first change of the
-- session. A deleted element keeps its owner, metaclass and Feature::isEnd, and a deleted reference its
-- source, property and target, for fabric.cleanup_cascade.
CREATE FUNCTION fabric.ensure_head_change()
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
    CREATE TEMP TABLE IF NOT EXISTS head_change (
        branch_id   uuid    NOT NULL,
        identity_id uuid    NOT NULL,
        is_deleted  boolean NOT NULL,
        owner_id    uuid    NULL,
        class_kind  smallint NOT NULL,
        is_end      boolean NOT NULL,

        -- deleted by fabric.cleanup_cascade because an end lost what defines it
        is_derived_end boolean NOT NULL DEFAULT false,
        PRIMARY KEY (branch_id, identity_id)
    ) ON COMMIT DELETE ROWS;

    CREATE TEMP TABLE IF NOT EXISTS head_reference_change (
        branch_id   uuid    NOT NULL,
        source_id   uuid    NOT NULL,
        property    text    NOT NULL,
        target_id   uuid    NOT NULL,
        is_relationship_end boolean NOT NULL
    ) ON COMMIT DELETE ROWS;

    -- the data whose owner the change set or changed, for fabric.ownership_cycles
    CREATE TEMP TABLE IF NOT EXISTS head_moved (
        identity_id uuid PRIMARY KEY
    ) ON COMMIT DELETE ROWS;
END;
$$;

-- A deleted ownedRelatedElement takes its owning relationship with it (its related element is gone, API
-- §7.2.3); an owner that survives gets a new version, since its ownedRelationship or ownedRelatedElement changed. A cascade never
-- leaves the partition of its branch, so every row of the statement belongs to one branch.
CREATE FUNCTION fabric.capture_element_deletion()
RETURNS trigger
LANGUAGE plpgsql
AS $$
DECLARE
    v_branch uuid;
    v_elements text;
BEGIN
    SELECT gone.branch_id INTO v_branch FROM gone LIMIT 1;

    IF v_branch IS NULL THEN
        RETURN NULL;
    END IF;

    v_elements := fabric.head_element_partition(v_branch);

    PERFORM fabric.ensure_head_change();

    INSERT INTO pg_temp.head_change (branch_id, identity_id, is_deleted, owner_id, class_kind, is_end)
    SELECT branch_id, identity_id, true, owner_id, class_kind, is_end FROM gone
    ON CONFLICT (branch_id, identity_id) DO UPDATE SET is_deleted = true, owner_id = EXCLUDED.owner_id, class_kind = EXCLUDED.class_kind, is_end = EXCLUDED.is_end;

    EXECUTE format('DELETE FROM fabric.%I AS owner USING gone '
                   || 'WHERE owner.identity_id = gone.owner_id AND gone.is_owned_related_element', v_elements);

    EXECUTE format('INSERT INTO pg_temp.head_change (branch_id, identity_id, is_deleted, owner_id, class_kind, is_end) '
                   || 'SELECT DISTINCT $1, owner.identity_id, false, owner.owner_id, owner.class_kind, owner.is_end FROM gone '
                   || 'JOIN fabric.%I AS owner ON owner.identity_id = gone.owner_id '
                   || 'ON CONFLICT (branch_id, identity_id) DO NOTHING', v_elements) USING v_branch;

    RETURN NULL;
END;
$$;

CREATE TRIGGER trg_head_element_deletion
    AFTER DELETE ON fabric.head_element
    REFERENCING OLD TABLE AS gone
    FOR EACH STATEMENT EXECUTE FUNCTION fabric.capture_element_deletion();

-- A reference that disappears because its target did either deletes its relationship (an end) or
-- gives its surviving source a new version without it; one that disappears with its source deletes
-- the owning relationship it names. A reference the change rewrites keeps both alive and is ignored.
CREATE FUNCTION fabric.capture_reference_deletion()
RETURNS trigger
LANGUAGE plpgsql
AS $$
DECLARE
    v_branch uuid;
    v_elements text;
BEGIN
    SELECT gone.branch_id INTO v_branch FROM gone LIMIT 1;

    IF v_branch IS NULL THEN
        RETURN NULL;
    END IF;

    v_elements := fabric.head_element_partition(v_branch);

    PERFORM fabric.ensure_head_change();

    EXECUTE format('INSERT INTO pg_temp.head_reference_change (branch_id, source_id, property, target_id, is_relationship_end) '
                   || 'SELECT gone.branch_id, gone.source_id, gone.property, gone.target_id, gone.is_relationship_end FROM gone '
                   || 'WHERE NOT EXISTS (SELECT 1 FROM fabric.%I AS source WHERE source.identity_id = gone.source_id) '
                   || 'OR NOT EXISTS (SELECT 1 FROM fabric.%I AS target WHERE target.identity_id = gone.target_id)', v_elements, v_elements);

    EXECUTE format('DELETE FROM fabric.%I AS relationship USING gone '
                   || 'WHERE relationship.identity_id = gone.source_id AND gone.is_relationship_end '
                   || 'AND NOT EXISTS (SELECT 1 FROM fabric.%I AS target WHERE target.identity_id = gone.target_id)', v_elements, v_elements);

    EXECUTE format('INSERT INTO pg_temp.head_change (branch_id, identity_id, is_deleted, owner_id, class_kind, is_end) '
                   || 'SELECT DISTINCT $1, source.identity_id, false, source.owner_id, source.class_kind, source.is_end FROM gone '
                   || 'JOIN fabric.%I AS source ON source.identity_id = gone.source_id '
                   || 'WHERE NOT gone.is_relationship_end '
                   || 'AND NOT EXISTS (SELECT 1 FROM fabric.%I AS target WHERE target.identity_id = gone.target_id) '
                   || 'ON CONFLICT (branch_id, identity_id) DO NOTHING', v_elements, v_elements) USING v_branch;

    EXECUTE format('DELETE FROM fabric.%I AS owner USING gone '
                   || 'WHERE owner.identity_id = gone.target_id AND gone.is_owning_relationship '
                   || 'AND NOT EXISTS (SELECT 1 FROM fabric.%I AS source WHERE source.identity_id = gone.source_id)', v_elements, v_elements);

    RETURN NULL;
END;
$$;

CREATE TRIGGER trg_head_reference_deletion
    AFTER DELETE ON fabric.head_reference
    REFERENCING OLD TABLE AS gone
    FOR EACH STATEMENT EXECUTE FUNCTION fabric.capture_reference_deletion();

------------------------------------------------------------------------------------------------
-- 3. Functions of the commit pipeline
------------------------------------------------------------------------------------------------

-- Opens a change on a branch: queues behind any other change on the same branch until it commits,
-- makes sure the session's capture table exists, and returns the head the new commit builds on.
CREATE FUNCTION fabric.begin_head_change(p_branch_id uuid)
RETURNS uuid
LANGUAGE plpgsql
AS $$
DECLARE
    v_head uuid;
BEGIN
    SELECT head_commit_id INTO v_head FROM sysml2.branch WHERE id = p_branch_id AND deleted IS NULL FOR UPDATE;

    IF v_head IS NULL THEN
        RAISE EXCEPTION 'branch % does not exist', p_branch_id USING ERRCODE = 'no_data_found';
    END IF;

    IF to_regclass('fabric.' || fabric.head_element_partition(p_branch_id)) IS NULL THEN
        RAISE EXCEPTION 'branch % has no head graph', p_branch_id USING ERRCODE = 'object_not_in_prerequisite_state';
    END IF;

    PERFORM fabric.ensure_head_change();

    RETURN v_head;
END;
$$;

-- Writes data of the change into the head with their references: a row is created or replaced whatever
-- its history, so a stale write on deleted data restores it (update wins). The service restores what it
-- depends on through fabric.unsettled.
CREATE FUNCTION fabric.put_head_elements(p_branch_id uuid, p_project_id uuid,
    p_identity_ids uuid[], p_version_ids uuid[], p_class_kinds smallint[], p_owner_ids uuid[], p_is_owned_related_elements boolean[], p_is_relationships boolean[],
    p_is_ends boolean[], p_source_ids uuid[], p_properties text[], p_ordinals int[], p_target_ids uuid[], p_is_relationship_ends boolean[],
    p_is_owning_relationships boolean[])
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_references text := fabric.head_reference_partition(p_branch_id);
BEGIN
    EXECUTE fabric.insert_head_elements(v_elements)
            || 'SELECT $1, element.identity_id, $2, element.version_id, element.class_kind, element.owner_id, element.is_owned_related_element, '
            || 'element.is_relationship, element.is_end '
            || 'FROM unnest($3, $4, $5, $6, $7, $8, $9) AS element (identity_id, version_id, class_kind, owner_id, is_owned_related_element, is_relationship, is_end) '
            || 'ON CONFLICT (branch_id, identity_id) DO UPDATE SET version_id = EXCLUDED.version_id, owner_id = EXCLUDED.owner_id, '
            || 'is_owned_related_element = EXCLUDED.is_owned_related_element, is_end = EXCLUDED.is_end'
        USING p_branch_id, p_project_id, p_identity_ids, p_version_ids, p_class_kinds, p_owner_ids, p_is_owned_related_elements, p_is_relationships, p_is_ends;

    EXECUTE format('DELETE FROM fabric.%I WHERE source_id = ANY ($1)', v_references) USING p_identity_ids;

    EXECUTE format('INSERT INTO fabric.%I (branch_id, source_id, property, ordinal, target_id, is_relationship_end, is_owning_relationship) '
                   || 'SELECT $1, reference.source_id, reference.property, reference.ordinal, reference.target_id, reference.is_end, reference.is_owning '
                   || 'FROM unnest($3, $4, $5, $6, $7, $8) AS reference (source_id, property, ordinal, target_id, is_end, is_owning) '
                   || 'JOIN sysml2.data_identity AS target ON target.id = reference.target_id AND target.project_id = $2', v_references)
        USING p_branch_id, p_project_id, p_source_ids, p_properties, p_ordinals, p_target_ids, p_is_relationship_ends, p_is_owning_relationships;
END;
$$;

-- Deletes an element from the head; false when it was already gone (a no-op deletion, API §7.1.2).
CREATE FUNCTION fabric.delete_head_element(p_branch_id uuid, p_identity_id uuid)
RETURNS boolean
LANGUAGE plpgsql
AS $$
DECLARE
    v_count bigint;
BEGIN
    EXECUTE format('DELETE FROM fabric.%I WHERE identity_id = $1', fabric.head_element_partition(p_branch_id)) USING p_identity_id;

    GET DIAGNOSTICS v_count = ROW_COUNT;

    RETURN v_count > 0;
END;
$$;

-- What the change wrote that depends on data the head does not hold: an element whose owner is
-- missing, a reference whose target is missing. The service restores the missing data (update wins)
-- and calls again. An owner that is data of another project is told apart: it can never be restored.
CREATE FUNCTION fabric.unsettled(p_branch_id uuid, p_project_id uuid, p_written uuid[])
RETURNS TABLE (identity_id uuid, missing_id uuid, kind text)
LANGUAGE plpgsql
STABLE
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
BEGIN
    RETURN QUERY EXECUTE format(
        'SELECT element.identity_id, element.owner_id, '
        || 'CASE WHEN EXISTS (SELECT 1 FROM sysml2.data_identity AS owner_identity '
        || 'WHERE owner_identity.id = element.owner_id AND owner_identity.project_id <> $2) THEN ''foreignOwner'' ELSE ''owner'' END '
        || 'FROM fabric.%I AS element '
        || 'WHERE element.identity_id = ANY ($1) AND element.owner_id IS NOT NULL '
        || 'AND NOT EXISTS (SELECT 1 FROM fabric.%I AS owner WHERE owner.identity_id = element.owner_id) '
        || 'UNION ALL '
        || 'SELECT reference.source_id, reference.target_id, CASE WHEN reference.is_relationship_end THEN ''end'' ELSE ''reference'' END '
        || 'FROM fabric.%I AS reference '
        || 'WHERE reference.source_id = ANY ($1) '
        || 'AND NOT EXISTS (SELECT 1 FROM fabric.%I AS target WHERE target.identity_id = reference.target_id)',
        v_elements, v_elements, fabric.head_reference_partition(p_branch_id), v_elements) USING p_written, p_project_id;
END;
$$;

-- The ownership cycles through data whose owner the change set or changed, as that data and its owners
-- up to itself, following both ownerships (owner_id, and the owningRelationship of a relationship whose
-- owner_id is its owningRelatedElement). A new cycle holds moved data, so a walk stops at moved data
-- smaller than its start: only the smallest moved data of a cycle walks all of it.
CREATE FUNCTION fabric.ownership_cycles(p_branch_id uuid, p_moved_ids uuid[])
RETURNS TABLE (identity_id uuid, cycle uuid[])
LANGUAGE plpgsql
AS $$
DECLARE
    v_owners text;
BEGIN
    PERFORM fabric.ensure_head_change();

    DELETE FROM pg_temp.head_moved;
    INSERT INTO pg_temp.head_moved (identity_id) SELECT DISTINCT moved_id FROM unnest(p_moved_ids) AS moved_id;
    ANALYZE pg_temp.head_moved;

    v_owners := format('SELECT owned.owner_id FROM fabric.%I AS owned WHERE owned.branch_id = $1 AND owned.identity_id = %%1$s AND owned.owner_id IS NOT NULL '
                       || 'UNION ALL '
                       || 'SELECT owning.target_id FROM fabric.%I AS owning WHERE owning.branch_id = $1 AND owning.source_id = %%1$s AND owning.is_owning_relationship',
                       fabric.head_element_partition(p_branch_id), fabric.head_reference_partition(p_branch_id));

    RETURN QUERY EXECUTE
        'WITH RECURSIVE walk (start_id, node_id, path) AS ('
        || 'SELECT moved.identity_id, owner.owner_id, ARRAY[owner.owner_id] FROM pg_temp.head_moved AS moved '
        || 'CROSS JOIN LATERAL (' || format(v_owners, 'moved.identity_id') || ') AS owner (owner_id) '
        || 'UNION ALL '
        || 'SELECT walk.start_id, owner.owner_id, walk.path || owner.owner_id FROM walk '
        || 'CROSS JOIN LATERAL (' || format(v_owners, 'walk.node_id') || ') AS owner (owner_id) '
        || 'WHERE walk.node_id <> walk.start_id AND owner.owner_id <> ALL (walk.path) '
        || 'AND NOT EXISTS (SELECT 1 FROM pg_temp.head_moved AS moved WHERE moved.identity_id = walk.node_id AND moved.identity_id < walk.start_id)'
        || ') SELECT DISTINCT walk.start_id, walk.path FROM walk WHERE walk.node_id = walk.start_id'
        USING p_branch_id;
END;
$$;

-- What the cascade touched since begin_head_change: deleted identities need a tombstone when they
-- existed before the change; the others need a new version.
CREATE FUNCTION fabric.head_changes(p_branch_id uuid)
RETURNS TABLE (identity_id uuid, is_deleted boolean)
LANGUAGE plpgsql
STABLE
AS $$
BEGIN
    RETURN QUERY SELECT change.identity_id, change.is_deleted FROM pg_temp.head_change change WHERE change.branch_id = p_branch_id;
END;
$$;

-- Deletes relationships whose derived ends lost what defined them, and marks them in the capture so
-- that the relationships specializing them are judged in turn.
CREATE FUNCTION fabric.delete_for_derived_ends(p_branch_id uuid, p_identity_ids uuid[])
RETURNS int
LANGUAGE plpgsql
AS $$
BEGIN
    IF p_identity_ids IS NULL THEN
        RETURN 0;
    END IF;

    EXECUTE format('DELETE FROM fabric.%I WHERE identity_id = ANY ($1)', fabric.head_element_partition(p_branch_id)) USING p_identity_ids;

    UPDATE pg_temp.head_change SET is_derived_end = true WHERE branch_id = p_branch_id AND identity_id = ANY (p_identity_ids);

    RETURN cardinality(p_identity_ids);
END;
$$;

-- Deletes what the cascade of the change left incoherent, through the head so that the capture records
-- it, until a round deletes nothing. A lost row is one the cascade deleted that the change did not ask
-- to delete: the clean-up repairs what the cascade broke, never what the client did (a client may re-point
-- an end within one commit). Models the client leaves incomplete are not repaired either.
--   1. A live feature that owns a lost FeatureChaining is deleted: a chained feature means its chain
--      (KerML §7.3.4.6).
--   2. The connector or association whose end owned a lost ReferenceSubsetting (a connector) or a lost
--      FeatureTyping (an association) is deleted: the end lost what defined its derived related element
--      (API §7.2.3, Connector::relatedFeature and Association::relatedType).
--   3. A connector or association whose lost specialization or conjugation named a relationship deleted
--      by rule 2 or 3 is deleted, unless it owns as many live end features defined the same way as that
--      relationship had end features (KerML checkFeatureEndRedefinition). A connector typed by an
--      association is never reached: association ends carry no reference subsetting.
-- Kinds are given as sysml2.class_kind identifiers; the specialization kinds include the conjugations.
CREATE FUNCTION fabric.cleanup_cascade(p_branch_id uuid, p_requested_ids uuid[], p_connector_kinds smallint[], p_association_kinds smallint[],
    p_reference_subsetting_kinds smallint[], p_typing_kinds smallint[], p_chaining_kinds smallint[], p_specialization_kinds smallint[])
RETURNS TABLE (chained_features int, relationships int, specializing_relationships int)
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_max_rounds constant int := 100;
    v_round int := 0;
    v_count bigint;
    v_targets uuid[];
    v_deleted int;
BEGIN
    chained_features := 0;
    relationships := 0;
    specializing_relationships := 0;

    LOOP
        IF v_round = v_max_rounds THEN
            RAISE EXCEPTION 'cleaning up the cascade on branch % did not settle in % rounds', p_branch_id, v_max_rounds USING ERRCODE = 'program_limit_exceeded';
        END IF;

        v_round := v_round + 1;

        EXECUTE format('DELETE FROM fabric.%I AS feature USING pg_temp.head_change AS chaining '
                       || 'WHERE chaining.branch_id = $1 AND chaining.is_deleted AND chaining.identity_id <> ALL ($2) AND chaining.class_kind = ANY ($3) '
                       || 'AND feature.identity_id = chaining.owner_id', v_elements)
            USING p_branch_id, p_requested_ids, p_chaining_kinds;

        GET DIAGNOSTICS v_count = ROW_COUNT;

        chained_features := chained_features + v_count;
        v_deleted := v_count;

        EXECUTE format('SELECT array_agg(DISTINCT relationship.identity_id) '
                       || 'FROM pg_temp.head_change AS lost '
                       || 'JOIN fabric.%I AS end_feature ON end_feature.identity_id = lost.owner_id AND end_feature.is_end '
                       || 'JOIN fabric.%I AS membership ON membership.identity_id = end_feature.owner_id '
                       || 'JOIN fabric.%I AS relationship ON relationship.identity_id = membership.owner_id '
                       || 'WHERE lost.branch_id = $1 AND lost.is_deleted AND lost.identity_id <> ALL ($2) '
                       || 'AND ((relationship.class_kind = ANY ($3) AND lost.class_kind = ANY ($5)) OR (relationship.class_kind = ANY ($4) AND lost.class_kind = ANY ($6)))',
                       v_elements, v_elements, v_elements)
            INTO v_targets USING p_branch_id, p_requested_ids, p_connector_kinds, p_association_kinds, p_reference_subsetting_kinds, p_typing_kinds;

        v_count := fabric.delete_for_derived_ends(p_branch_id, v_targets);
        relationships := relationships + v_count;
        v_deleted := v_deleted + v_count;

        EXECUTE format('WITH lost_specialization AS ('
                       || 'SELECT specialization.owner_id AS specific_id, derived.identity_id AS general_id, derived.class_kind AS general_kind '
                       || 'FROM pg_temp.head_change AS specialization '
                       || 'JOIN pg_temp.head_reference_change AS general_end ON general_end.branch_id = specialization.branch_id '
                       || 'AND general_end.source_id = specialization.identity_id AND general_end.is_relationship_end '
                       || 'JOIN pg_temp.head_change AS derived ON derived.branch_id = specialization.branch_id AND derived.identity_id = general_end.target_id '
                       || 'AND derived.is_derived_end '
                       || 'WHERE specialization.branch_id = $1 AND specialization.is_deleted AND specialization.identity_id <> ALL ($2) '
                       || 'AND specialization.class_kind = ANY ($7)'
                       || '), pair AS ('
                       || 'SELECT DISTINCT specific.identity_id AS specific_id, specific.class_kind = ANY ($3) AS is_connector, lost.general_id '
                       || 'FROM lost_specialization AS lost '
                       || 'JOIN fabric.%I AS specific ON specific.identity_id = lost.specific_id '
                       || 'WHERE (specific.class_kind = ANY ($3) AND lost.general_kind = ANY ($3)) OR (specific.class_kind = ANY ($4) AND lost.general_kind = ANY ($4))'
                       || '), required AS ('
                       || 'SELECT pair.specific_id, pair.general_id, count(DISTINCT general_end.identity_id) AS end_count '
                       || 'FROM pair '
                       || 'JOIN pg_temp.head_change AS general_membership ON general_membership.branch_id = $1 AND general_membership.is_deleted '
                       || 'AND general_membership.owner_id = pair.general_id '
                       || 'JOIN pg_temp.head_change AS general_end ON general_end.branch_id = $1 AND general_end.is_deleted '
                       || 'AND general_end.owner_id = general_membership.identity_id AND general_end.is_end '
                       || 'GROUP BY pair.specific_id, pair.general_id'
                       || '), owned AS ('
                       || 'SELECT specific.specific_id, count(DISTINCT own_end.identity_id) AS end_count '
                       || 'FROM (SELECT DISTINCT pair.specific_id, pair.is_connector FROM pair) AS specific '
                       || 'JOIN fabric.%I AS own_membership ON own_membership.owner_id = specific.specific_id '
                       || 'JOIN fabric.%I AS own_end ON own_end.owner_id = own_membership.identity_id AND own_end.is_end '
                       || 'WHERE EXISTS (SELECT 1 FROM fabric.%I AS defining WHERE defining.owner_id = own_end.identity_id '
                       || 'AND defining.class_kind = ANY (CASE WHEN specific.is_connector THEN $5 ELSE $6 END)) '
                       || 'GROUP BY specific.specific_id'
                       || ') SELECT array_agg(DISTINCT required.specific_id) '
                       || 'FROM required LEFT JOIN owned ON owned.specific_id = required.specific_id '
                       || 'WHERE COALESCE(owned.end_count, 0) < required.end_count',
                       v_elements, v_elements, v_elements, v_elements)
            INTO v_targets
            USING p_branch_id, p_requested_ids, p_connector_kinds, p_association_kinds, p_reference_subsetting_kinds, p_typing_kinds, p_specialization_kinds;

        v_count := fabric.delete_for_derived_ends(p_branch_id, v_targets);
        specializing_relationships := specializing_relationships + v_count;
        v_deleted := v_deleted + v_count;

        EXIT WHEN v_deleted = 0;
    END LOOP;

    RETURN NEXT;
END;
$$;

-- Points the head rows of the versions a commit wrote at those versions.
CREATE FUNCTION fabric.set_head_versions(p_branch_id uuid, p_identity_ids uuid[], p_version_ids uuid[])
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
    EXECUTE format('UPDATE fabric.%I AS head SET version_id = written.version_id '
                   || 'FROM unnest($1, $2) AS written (identity_id, version_id) '
                   || 'WHERE head.identity_id = written.identity_id', fabric.head_element_partition(p_branch_id))
        USING p_identity_ids, p_version_ids;
END;
$$;

------------------------------------------------------------------------------------------------
-- 4. Branch heads: one partition per branch
------------------------------------------------------------------------------------------------

-- A branch head is created in two steps around standalone tables, so that its rows are loaded, and
-- rewound when needed, before any key, index or trigger exists: fabric.stage_branch_head creates
-- and fills the tables, fabric.attach_branch_head builds keys and indexes set-wise, then attaches.

-- Stages the head of a new branch as two standalone tables. From another branch, both tables are
-- copied by one statement, so that they hold that branch's head graph in one snapshot, and the head
-- commit of that snapshot is returned; the source is not locked, so changes on it go on meanwhile.
-- NULL, with nothing copied, when there is no source or it is deleted or has an empty head graph.
CREATE FUNCTION fabric.stage_branch_head(p_branch_id uuid, p_from_branch_id uuid DEFAULT NULL)
RETURNS uuid
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_references text := fabric.head_reference_partition(p_branch_id);
    v_head uuid;
BEGIN
    EXECUTE format('CREATE TABLE fabric.%I (LIKE fabric.head_element INCLUDING DEFAULTS INCLUDING CONSTRAINTS)', v_elements);
    EXECUTE format('CREATE TABLE fabric.%I (LIKE fabric.head_reference INCLUDING DEFAULTS INCLUDING CONSTRAINTS)', v_references);

    IF p_from_branch_id IS NOT NULL THEN
        EXECUTE format(
            'WITH source AS ('
            || 'SELECT branch.head_commit_id FROM sysml2.branch AS branch '
            || 'WHERE branch.id = $2 AND branch.deleted IS NULL '
            || 'AND EXISTS (SELECT 1 FROM fabric.head_element AS held WHERE held.branch_id = $2)'
            || '), copied_elements AS ('
            || 'INSERT INTO fabric.%I '
            || 'SELECT $1, identity_id, project_id, version_id, class_kind, owner_id, is_owned_related_element, is_relationship, is_end '
            || 'FROM fabric.head_element WHERE branch_id = $2 AND EXISTS (SELECT 1 FROM source)'
            || '), copied_references AS ('
            || 'INSERT INTO fabric.%I '
            || 'SELECT $1, source_id, property, ordinal, target_id, is_relationship_end, is_owning_relationship '
            || 'FROM fabric.head_reference WHERE branch_id = $2 AND EXISTS (SELECT 1 FROM source)'
            || ') SELECT head_commit_id FROM source', v_elements, v_references) INTO v_head USING p_branch_id, p_from_branch_id;
    END IF;

    RETURN v_head;
END;
$$;

-- Rewinds a staged head to the state at an older commit: the data versioned since that commit is
-- removed with its references and the references to the data that commit did not hold, then the data
-- it held is written back with its version, owner and references at that commit; references are kept
-- to data identities of the project only, as the commit pipeline keeps them. Then an owner or a
-- reference target the rewound head does not hold is dropped, copied rows included, as a head built
-- from the state at that commit drops them, so that a history holding a reference to data deleted
-- before reference removal existed still attaches.
CREATE FUNCTION fabric.rewind_staged_head(p_branch_id uuid, p_project_id uuid, p_changed_ids uuid[],
    p_identity_ids uuid[], p_version_ids uuid[], p_class_kinds smallint[], p_owner_ids uuid[], p_is_owned_related_elements boolean[], p_is_relationships boolean[],
    p_is_ends boolean[], p_source_ids uuid[], p_properties text[], p_ordinals int[], p_target_ids uuid[], p_is_relationship_ends boolean[],
    p_is_owning_relationships boolean[])
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_references text := fabric.head_reference_partition(p_branch_id);
BEGIN
    EXECUTE format('DELETE FROM fabric.%I WHERE identity_id = ANY ($1)', v_elements) USING p_changed_ids;
    EXECUTE format('DELETE FROM fabric.%I WHERE source_id = ANY ($1) OR (target_id = ANY ($1) AND target_id <> ALL ($2))', v_references)
        USING p_changed_ids, p_identity_ids;

    EXECUTE fabric.insert_head_elements(v_elements)
            || 'SELECT $1, element.identity_id, $2, element.version_id, element.class_kind, element.owner_id, element.is_owned_related_element, '
            || 'element.is_relationship, element.is_end '
            || 'FROM unnest($3, $4, $5, $6, $7, $8, $9) AS element (identity_id, version_id, class_kind, owner_id, is_owned_related_element, is_relationship, is_end)'
        USING p_branch_id, p_project_id, p_identity_ids, p_version_ids, p_class_kinds, p_owner_ids, p_is_owned_related_elements, p_is_relationships, p_is_ends;

    EXECUTE format('INSERT INTO fabric.%I (branch_id, source_id, property, ordinal, target_id, is_relationship_end, is_owning_relationship) '
                   || 'SELECT $1, reference.source_id, reference.property, reference.ordinal, reference.target_id, reference.is_end, reference.is_owning '
                   || 'FROM unnest($3, $4, $5, $6, $7, $8) AS reference (source_id, property, ordinal, target_id, is_end, is_owning) '
                   || 'JOIN sysml2.data_identity AS target ON target.id = reference.target_id AND target.project_id = $2', v_references)
        USING p_branch_id, p_project_id, p_source_ids, p_properties, p_ordinals, p_target_ids, p_is_relationship_ends, p_is_owning_relationships;

    EXECUTE format('UPDATE fabric.%I AS element SET owner_id = NULL '
                   || 'WHERE element.owner_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fabric.%I AS owner WHERE owner.identity_id = element.owner_id)',
                   v_elements, v_elements);
    EXECUTE format('DELETE FROM fabric.%I AS reference '
                   || 'WHERE NOT EXISTS (SELECT 1 FROM fabric.%I AS target WHERE target.identity_id = reference.target_id) '
                   || 'OR NOT EXISTS (SELECT 1 FROM fabric.%I AS source WHERE source.identity_id = reference.source_id)',
                   v_references, v_elements, v_elements);
END;
$$;

-- Attaches a staged head. Keys and indexes are built set-wise on the loaded rows. The owner, source
-- and target keys reference the partition's own element table: every row of a branch lives in its
-- partition, and no key references the parents or the partitions from outside. A cascade through
-- those keys deletes from the partition itself, which does not fire the statement triggers of the
-- parents, so the partitions carry the capture triggers as well.
-- Referential actions run immediately even on a deferrable constraint; only the existence checks wait
-- for the commit, so a change may insert an owned element before its owner.
-- The parents are locked first, elements before references as a change touches them, in SHARE UPDATE
-- EXCLUSIVE, the mode ATTACH needs, which changes and reads do not wait for.
CREATE FUNCTION fabric.attach_branch_head(p_branch_id uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_references text := fabric.head_reference_partition(p_branch_id);
    v_cascade text := 'ON DELETE CASCADE DEFERRABLE INITIALLY DEFERRED';
BEGIN
    LOCK TABLE ONLY fabric.head_element, ONLY fabric.head_reference IN SHARE UPDATE EXCLUSIVE MODE;

    EXECUTE format('ALTER TABLE fabric.%I ADD PRIMARY KEY (branch_id, identity_id)', v_elements);
    EXECUTE format('CREATE INDEX ON fabric.%I (branch_id, owner_id) WHERE owner_id IS NOT NULL', v_elements);
    EXECUTE format('ALTER TABLE fabric.%I ADD PRIMARY KEY (branch_id, source_id, property, ordinal)', v_references);
    EXECUTE format('CREATE INDEX ON fabric.%I (branch_id, target_id)', v_references);
    EXECUTE format('ALTER TABLE fabric.%I ADD CHECK (branch_id = %L)', v_elements, p_branch_id);
    EXECUTE format('ALTER TABLE fabric.%I ADD CHECK (branch_id = %L)', v_references, p_branch_id);
    EXECUTE format('ALTER TABLE fabric.%I ADD FOREIGN KEY (branch_id, owner_id) REFERENCES fabric.%I (branch_id, identity_id) %s',
                   v_elements, v_elements, v_cascade);
    EXECUTE format('ALTER TABLE fabric.%I ADD FOREIGN KEY (branch_id, source_id) REFERENCES fabric.%I (branch_id, identity_id) %s',
                   v_references, v_elements, v_cascade);
    EXECUTE format('ALTER TABLE fabric.%I ADD FOREIGN KEY (branch_id, target_id) REFERENCES fabric.%I (branch_id, identity_id) %s',
                   v_references, v_elements, v_cascade);

    EXECUTE format('ALTER TABLE fabric.head_element ATTACH PARTITION fabric.%I FOR VALUES IN (%L)', v_elements, p_branch_id);
    EXECUTE format('ALTER TABLE fabric.head_reference ATTACH PARTITION fabric.%I FOR VALUES IN (%L)', v_references, p_branch_id);

    EXECUTE format('CREATE TRIGGER trg_head_element_deletion AFTER DELETE ON fabric.%I REFERENCING OLD TABLE AS gone '
                   || 'FOR EACH STATEMENT EXECUTE FUNCTION fabric.capture_element_deletion()', v_elements);
    EXECUTE format('CREATE TRIGGER trg_head_reference_deletion AFTER DELETE ON fabric.%I REFERENCING OLD TABLE AS gone '
                   || 'FOR EACH STATEMENT EXECUTE FUNCTION fabric.capture_reference_deletion()', v_references);
END;
$$;

-- Creates the head of a branch in one call: a copy of the head graph of another branch as it stands,
-- or empty, which the service then fills from the state at the branch's head commit
-- (fabric.load_head_elements, then the references).
CREATE FUNCTION fabric.create_branch_head(p_branch_id uuid, p_from_branch_id uuid DEFAULT NULL)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
    PERFORM fabric.stage_branch_head(p_branch_id, p_from_branch_id);
    PERFORM fabric.attach_branch_head(p_branch_id);
END;
$$;

-- Empties a staged head before it is attached, when it is built rather than copied: its tables are
-- not partitions yet, so no reader can hold them. An attached head is never emptied in a request; a
-- deleted branch keeps its head until the service detaches and drops it in the background.
CREATE FUNCTION fabric.reset_staged_head(p_branch_id uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    v_elements text := fabric.head_element_partition(p_branch_id);
    v_references text := fabric.head_reference_partition(p_branch_id);
BEGIN
    IF EXISTS (SELECT 1 FROM pg_catalog.pg_inherits WHERE inhrelid = to_regclass('fabric.' || v_elements)) THEN
        RAISE EXCEPTION 'the head of branch % is attached and cannot be reset', p_branch_id USING ERRCODE = 'object_in_use';
    END IF;

    EXECUTE format('TRUNCATE fabric.%I, fabric.%I', v_elements, v_references);
END;
$$;

-- Fills an empty head with the data in effect at a commit, API data records included (they have
-- neither owner nor relationship row). Ownership comes from the child side
-- (relationship_version.owning_related_element, element_version.owning_relationship), the metaclass
-- from element_version and Feature::isEnd from feature_version; the references are written by the service.
CREATE FUNCTION fabric.load_head_elements(p_branch_id uuid, p_project_id uuid, p_commit_id uuid)
RETURNS bigint
LANGUAGE plpgsql
AS $$
DECLARE
    v_count bigint;
BEGIN
    EXECUTE fabric.insert_head_elements(fabric.head_element_partition(p_branch_id))
            || 'SELECT $1, state.identity_id, $2, state.version_id, element.class_kind, '
            || 'COALESCE(relationship.owning_related_element, element.owning_relationship), '
            || 'relationship.owning_related_element IS NULL AND element.owning_relationship IS NOT NULL, relationship.version_id IS NOT NULL, '
            || 'COALESCE(feature.is_end, false) '
            || 'FROM sysml2.resolve_commit_state($2, $3) AS state '
            || 'JOIN sysml2.element_version AS element ON element.project_id = $2 AND element.version_id = state.version_id '
            || 'LEFT JOIN sysml2.relationship_version AS relationship '
            || 'ON relationship.project_id = $2 AND relationship.version_id = state.version_id '
            || 'LEFT JOIN sysml2.feature_version AS feature ON feature.project_id = $2 AND feature.version_id = state.version_id'
        USING p_branch_id, p_project_id, p_commit_id;

    GET DIAGNOSTICS v_count = ROW_COUNT;

    RETURN v_count;
END;
$$;
