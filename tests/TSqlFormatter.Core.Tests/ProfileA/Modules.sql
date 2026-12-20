-- Reject updates
CREATE TRIGGER reject_update -- audit
ON dbo.items
AFTER UPDATE
AS
    RETURN;
GO

CREATE TRIGGER mark_update ON dbo.items AFTER UPDATE AS BEGIN ROLLBACK; END;
GO

CREATE FUNCTION dbo.answer ()
RETURNS INT
WITH EXECUTE AS CALLER -- use current permissions
BEGIN
    RETURN 42;
END;
GO
