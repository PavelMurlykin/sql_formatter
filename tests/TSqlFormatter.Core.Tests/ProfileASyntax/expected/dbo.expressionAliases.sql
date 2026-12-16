CREATE PROCEDURE dbo.expressionAliases
AS
BEGIN
    SET NOCOUNT ON;

    SELECT amount * 2 AS total FROM dbo.items;
END;
GO
