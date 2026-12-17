CREATE PROCEDURE dbo.mixed_name
    @id INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT pr.item_id AS [item_сode]
    FROM dbo.prices AS pr
    WHERE pr.item_id = @id;
END;
GO
