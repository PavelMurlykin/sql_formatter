CREATE PROCEDURE dbo.merge_price
    @item_id INT
    , @price INT
AS
BEGIN
    SET NOCOUNT ON;

    MERGE dbo.prices AS trg
    USING (SELECT @item_id AS item_id, @price AS price) AS src
        ON trg.item_id = src.item_id
    WHEN MATCHED -- Existing item
    AND -- Price changed
        trg.price <> src.price THEN
        UPDATE SET price = src.price;
END;
GO
