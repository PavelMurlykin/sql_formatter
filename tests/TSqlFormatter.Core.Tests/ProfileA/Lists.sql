SELECT TOP (1)
    item_id
    , label -- local name
    , owner_id
FROM dbo.items
ORDER BY item_id;

DECLARE @code VARCHAR(10) = 'a';
DECLARE @label VARCHAR(30) = 'Example';
SELECT
    LOWER(@code), -- normalized
    UPPER(@label), -- display
    CONCAT(@code, ' - ', @label) -- combined
;
GO
