CREATE VIEW dbo.search_items
AS
    SELECT
        item_id
        , item_code
    FROM dbo.inventory
    WHERE item_id > 0
        AND item_code IN ('paper'/* alternate items */)
        AND active = 1;
GO
