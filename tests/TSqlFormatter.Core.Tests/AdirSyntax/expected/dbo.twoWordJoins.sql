CREATE PROCEDURE dbo.twoWordJoins
AS
BEGIN
    SET NOCOUNT ON;

    SELECT a.id
    FROM dbo.a AS a
    INNER JOIN dbo.b AS b
        ON a.id = b.id
    LEFT JOIN dbo.c AS c
        ON c.id = b.id;
END;
GO
