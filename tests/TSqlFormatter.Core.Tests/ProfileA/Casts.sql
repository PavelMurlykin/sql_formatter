SELECT CAST(CASE WHEN i.amount > 0 AND i.is_active = 1 THEN 1 ELSE 0 END AS BIT) AS available
FROM dbo.items AS i;

SELECT CAST((SELECT v.label FROM (VALUES ('red & blue'), ('green & gold')) AS v (label) FOR XML AUTO, ROOT('items')) AS VARCHAR(500));
SELECT CAST((SELECT v.label FROM (VALUES ('red & blue'), ('green & gold')) AS v (label) FOR XML PATH('')) AS VARCHAR(500));
GO
