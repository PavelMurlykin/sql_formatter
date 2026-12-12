CREATE TABLE dbo.products
(
    id       INT         NOT NULL
    , code   VARCHAR(20) NOT NULL
    , active BIT         NOT NULL CONSTRAINT DF_products_active DEFAULT ((1))
    , CONSTRAINT PK_products PRIMARY KEY (id)
    , CONSTRAINT UQ_other UNIQUE NONCLUSTERED (code)
);
GO

CREATE NONCLUSTERED INDEX sample ON dbo.products (active);
GO

CREATE TRIGGER dbo.trg_sample ON dbo.products
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    RETURN;
END;
