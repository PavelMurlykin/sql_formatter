CREATE TABLE dbo.ranges
(
    id         INT NOT NULL
    , start_on DATE
    , first_yr AS YEAR(start_on) -- year
    , next_yr  AS YEAR(start_on) + 1 -- following year
);
GO

CREATE TABLE #items
(
    item_id             INT NOT NULL
    , long_display_name VARCHAR(80) NULL
    , doubled           AS item_id * 2
    , very_short_label  AS LEFT(long_display_name, 10)
);
GO
