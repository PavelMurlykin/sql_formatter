CREATE PROCEDURE dbo.log_failure
    @event_id INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE
        @message  NVARCHAR(MAX)
        , @module NVARCHAR(128) = OBJECT_NAME(@@PROCID);

    BEGIN TRY
        EXEC dbo.process_event
            @event_id = @event_id;
    END TRY
    BEGIN CATCH
        SET @message =
            CONCAT(
                      'Processing failure '
                      , ERROR_NUMBER()
                      , ' on line '
                      , ERROR_LINE()
                      , ' in module '
                      , ISNULL(ERROR_PROCEDURE(), 'Called from ' + @module)
                      , '. Original error: '
                      , ERROR_MESSAGE()
                  );

        EXEC dbo.write_event
            @message = @message;

        THROW;
    END CATCH;
END;
GO
