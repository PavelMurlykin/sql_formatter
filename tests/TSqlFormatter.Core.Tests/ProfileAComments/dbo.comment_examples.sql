CREATE PROCEDURE dbo.comment_examples
    @id INT
AS
BEGIN
    SET NOCOUNT ON;

    -- Line one
    -- and two
    -- and three
    SELECT pr.price

    --- Section ---
    FROM dbo.prices AS pr

    /*
    ** Price explanation
    */
    WHERE pr.item_id = @id;
END;
GO
