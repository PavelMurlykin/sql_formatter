CREATE PROCEDURE dbo.parenthesizeTop
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (2) id FROM dbo.items ORDER BY id;
END;
GO
