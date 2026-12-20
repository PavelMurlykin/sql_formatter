CREATE PROCEDURE dbo.omitParameterParentheses
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT @id AS id;
END;
GO
