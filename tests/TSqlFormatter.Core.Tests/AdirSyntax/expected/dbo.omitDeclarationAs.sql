CREATE PROCEDURE dbo.omitDeclarationAs
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @id INT = 1;

    SELECT @id AS id;
END;
GO
