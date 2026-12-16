CREATE PROCEDURE dbo.flattenElseIf
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @id = 0
    BEGIN
        SELECT -1 AS id;
    END;
    ELSE IF @id = 1
    BEGIN
        SELECT @id AS id;
    END;
END;
GO
