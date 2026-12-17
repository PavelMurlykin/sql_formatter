CREATE FUNCTION dbo.protected_text (@value VARCHAR(20))
RETURNS VARCHAR(20)
AS
BEGIN
    RETURN
        -- SQL Prompt formatting off
        REPLACE(
        REPLACE(@value, 'x', 'y')
        , 'a', 'b')
        -- SQL Prompt formatting on
END;
GO
