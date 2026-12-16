CREATE PROCEDURE dbo.explicitAliases
AS
BEGIN
    SET NOCOUNT ON;

    SELECT t.id AS item FROM dbo.items AS t;
END;
GO
