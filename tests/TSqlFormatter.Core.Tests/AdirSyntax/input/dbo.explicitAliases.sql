CREATE PROCEDURE dbo.explicitAliases
AS
BEGIN
    SET NOCOUNT ON;
    SELECT t.id    item FROM dbo.items   t;
END;
GO
