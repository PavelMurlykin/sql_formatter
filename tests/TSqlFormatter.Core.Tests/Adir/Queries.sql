CREATE FUNCTION dbo.active_items (@owner_id INT)
RETURNS TABLE
AS
    RETURN SELECT item_id, display_label, modified_date
           FROM dbo.items
           WHERE owner_id = @owner_id AND is_active = 1 AND modified_date IS NOT NULL;
GO

DECLARE @owner_id INT = 1;
IF NOT EXISTS (SELECT 1 FROM dbo.items WHERE owner_id = @owner_id AND is_active = 1)
    RETURN;

SELECT a.item_id
    , b.label
FROM dbo.items AS a
INNER JOIN
(
    SELECT l.item_id
        , l.label -- visible label
    FROM dbo.labels AS l
    INNER JOIN dbo.languages AS t
        ON t.id = l.lang_id
) AS b
    ON b.item_id = a.item_id;
GO
