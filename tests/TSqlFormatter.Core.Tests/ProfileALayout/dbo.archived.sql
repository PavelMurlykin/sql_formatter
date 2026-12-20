CREATE VIEW dbo.archived
AS
SELECT item_id, title, created_on
FROM dbo.entries
WHERE created_on < CONVERT(DATETIME, CONVERT(VARCHAR(10), GETDATE(), 101))

UNION

SELECT item_id, title, created_on
FROM dbo.archive;
GO
