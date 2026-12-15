CREATE VIEW dbo.report_items
AS
SELECT
s.item_id,
/*
s.previous_amount,
s.previous_units,
*/
s.amount,
s.units
FROM dbo.inventory AS s;
GO
