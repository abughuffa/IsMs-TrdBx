
-- SELECT id,
--        "SNo",
--        "UnitName",
--        COUNT(*) OVER () AS "total_count"
-- FROM public."TrackingUnits"
-- WHERE "UStatus" = 4
--   AND "CustomerId" IN (
--       SELECT id
--       FROM public."Customers"
--       WHERE "ParentId" = (
--           SELECT id
--           FROM public."Customers"
--           WHERE "ParentId" IS NULL
--             AND "Account" = 'IndAc-Osama'
--       )
--   )
-- ORDER BY "UnitName" DESC;


SELECT id,
       "SNo",
       "UnitName",
       COUNT(*) OVER () AS "total_count"
FROM public."TrackingUnits"
WHERE "UStatus" = 4
  AND "CustomerId" = (
      SELECT id
      FROM public."Customers"
          WHERE "ParentId" IS NULL
            AND "Account" = 'IndAc-0001'
  )
ORDER BY "UnitName" DESC;