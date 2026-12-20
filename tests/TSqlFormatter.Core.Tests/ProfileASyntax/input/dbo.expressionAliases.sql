CREATE PROCEDURE dbo.expressionAliases
AS
BEGIN
    SET NOCOUNT ON;
    SELECT total = amount * 2 FROM dbo.items;
END;
GO
