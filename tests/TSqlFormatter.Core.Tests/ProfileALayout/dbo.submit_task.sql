CREATE PROCEDURE dbo.submit_task
    @skip         BIT
    , @batch   AS dbo.items READONLY
    , @item_id    INT       = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    IF @skip = 0
    BEGIN
        SELECT @item_id = COUNT(1) FROM @batch;
    END
    ELSE
    BEGIN
        SET @item_id = 0;
    END;
END;
GO
