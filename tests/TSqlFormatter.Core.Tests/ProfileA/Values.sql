SELECT v.id
    , v.label
FROM
(
    VALUES
        (1, 'First available item with a long label')
        , (2, 'Second available item with a long label')
        , (3, 'Last available item with a long label')
) AS v (id, label)
WHERE v.id > 1;
GO

SELECT v.id
FROM
(VALUES
    (1, 'a')) AS v (id, label)
LEFT JOIN dbo.items AS i
    ON i.item_id = v.id AND i.label = v.label
WHERE i.item_id IS NULL;
GO
