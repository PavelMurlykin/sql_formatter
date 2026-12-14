CREATE PROCEDURE dbo.report_failure
    @batch_id INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE
        @failure_id INT
        , @detail   NVARCHAR(MAX)
        , @module   NVARCHAR(128) = OBJECT_NAME(@@PROCID);

    BEGIN TRY
        EXEC dbo.process_batch
            @batch_id = @batch_id;
    END TRY
    BEGIN CATCH
        SET @failure_id = ERROR_NUMBER();

        SET @detail =
            IIF(
                   @failure_id < 50000
                   , CONCAT(
                               'Ошибка обработки № '
                               , @failure_id
                               , ' в строке '
                               , ERROR_LINE()
                               , ' при вызове модуля '
                               , ISNULL(ERROR_PROCEDURE(), 'Вызов из ' + @module)
                               , '. Описание ошибки: '
                               , ERROR_MESSAGE()
                           )
                   , ERROR_MESSAGE()
               );

        EXEC dbo.write_event
            @message = @detail;

        THROW;
    END CATCH;
END;
GO
