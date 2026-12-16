CREATE PROCEDURE dbo.wrapWhileBodies
    @id INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @n INT = 0;
    WHILE @n < @id SET @n += 1;
    SELECT @n AS id;
END;
GO
