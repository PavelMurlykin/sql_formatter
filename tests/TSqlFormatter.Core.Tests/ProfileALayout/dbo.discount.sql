CREATE VIEW dbo.discount
AS
    SELECT
        1 AS item_id
        , IIF(3 > 2, -1, 1) * -- sign
        IIF(4 < 10, -1, 1) * -- weight
        IIF(5 > 4 AND 2 < 7, -1, 1) * 100 AS amount;
GO
