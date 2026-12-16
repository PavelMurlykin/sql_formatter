CREATE PROCEDURE dbo.wrapWhileBodies
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @n INT = 0;

    WHILE @n < @id
    BEGIN
        SET @n += 1;
    END;

    SELECT @n AS id;
END;
GO
