UPDATE i SET
    label = s.label
    , modified_date = GETDATE()
FROM dbo.items AS i
INNER JOIN dbo.staging AS s
    ON s.item_id = i.item_id

;WITH ids AS (SELECT item_id FROM dbo.items)
SELECT item_id FROM ids;
GO

SELECT [catch].id AS [cоde] FROM dbo.items AS [catch] WHERE [catch].id > 0;
GO

DECLARE @flag BIT = 1;
IF @flag = 1
BEGIN
    PRINT 'ok'
    RETURN;
END
ELSE
BEGIN
    BEGIN
        PRINT 'ok'
        -- keep this branch
        RETURN
    END
END
GO
