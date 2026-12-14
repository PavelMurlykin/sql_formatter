CREATE VIEW dbo.previous_balance
AS
    SELECT
        bl.balance_id
        , LAG(bl.reported_closing_balance, 1, bl.initial_opening_balance) OVER
        (
            PARTITION BY bl.account_id, bl.currency_code
            ORDER BY bl.business_date DESC, bl.balance_id DESC
        ) AS previous_balance
    FROM dbo.account_balance AS bl;
GO
