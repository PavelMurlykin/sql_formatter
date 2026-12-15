CREATE FUNCTION dbo.measure (@size INT)
RETURNS INT
AS
	BEGIN
		DECLARE @area INT;
		SET @area = @size * @size;
		RETURN @area;
	END;
GO
