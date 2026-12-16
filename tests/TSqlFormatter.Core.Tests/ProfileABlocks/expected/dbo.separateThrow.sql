CREATE PROCEDURE dbo.separateThrow
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @id = 0
    BEGIN;
        THROW 50000, 'Example', 1;
    END;
END;
GO
