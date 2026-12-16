CREATE PROCEDURE dbo.wrapIfBranches
    @id INT
AS
BEGIN
    SET NOCOUNT ON;
    IF @id = 0 SELECT -1 AS id; ELSE SELECT @id AS id;
END;
GO
