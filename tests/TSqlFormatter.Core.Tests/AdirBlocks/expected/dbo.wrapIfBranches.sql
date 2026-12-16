CREATE PROCEDURE dbo.wrapIfBranches
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @id = 0
    BEGIN
        SELECT -1 AS id;
    END;
    ELSE
    BEGIN
        SELECT @id AS id;
    END;
END;
GO
