CREATE PROCEDURE dbo.make_note
    @note VARCHAR(255) OUTPUT
    , @records INT
    , @size INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        @note =
        CONVERT(VARCHAR(255), @note + CONCAT('Items processed in the most recent processing window ', @records, ' with the total number of recorded attributes ', @size, ' end of sample.'));
END;
GO
