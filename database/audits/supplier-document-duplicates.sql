-- Read-only audit. Does not change suppliers, indexes or constraints.
BEGIN TRANSACTION READ ONLY;
WITH documents AS (
    SELECT regexp_replace("Document", '[^0-9]', '', 'g') AS document, count(*) AS records
    FROM suppliers
    GROUP BY 1
)
SELECT coalesce(sum(records), 0) AS supplier_records,
       count(*) FILTER (WHERE records > 1) AS normalized_duplicate_groups,
       coalesce(sum(records) FILTER (WHERE records > 1), 0) AS records_in_duplicate_groups
FROM documents;

SELECT indexname, indexdef
FROM pg_indexes
WHERE schemaname = 'public' AND tablename = 'suppliers'
  AND indexname = 'IX_suppliers_Document';
COMMIT;
