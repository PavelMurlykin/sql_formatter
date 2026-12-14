CREATE PROCEDURE dbo.latest_shipment
    @customer_id INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1) WITH TIES
        sh.shipment_id
        , sh.status_code
    FROM dbo.shipment_event AS sh
    WHERE sh.customer_id = @customer_id
    ORDER BY ROW_NUMBER() OVER
    (
        PARTITION BY sh.distribution_center_id, sh.destination_location_id, sh.delivery_service_id, sh.shipment_id
        ORDER BY sh.processed_at DESC, sh.shipment_event_id DESC
    );
END;
GO
