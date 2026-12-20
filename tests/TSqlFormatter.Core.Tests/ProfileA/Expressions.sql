CREATE FUNCTION dbo.numbers (@last INT)
RETURNS TABLE
AS
    RETURN
    WITH seq AS
    (
        SELECT 1 AS n
        UNION ALL
        SELECT n + 1 FROM seq WHERE n < @last
    )
    SELECT n FROM seq;
GO

CREATE FUNCTION dbo.full_code (@prefix VARCHAR(3), @code VARCHAR(8))
RETURNS VARCHAR(12)
AS
BEGIN
    RETURN CAST(CONCAT(@prefix, '-', @code) AS VARCHAR(12));
END;
GO
