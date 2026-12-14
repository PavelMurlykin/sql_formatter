CREATE VIEW dbo.account_running_total
AS
    SELECT
        le.event_id
        , SUM(le.amount) OVER
        (
            PARTITION BY le.account_id, le.currency_code, le.accounting_period
            ORDER BY le.effective_date DESC, le.event_id ASC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW
        ) AS running_total
    FROM dbo.ledger_entry AS le;
GO
