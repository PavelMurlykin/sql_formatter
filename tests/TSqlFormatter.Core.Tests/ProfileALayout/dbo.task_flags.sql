CREATE PROCEDURE dbo.task_flags
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE
        @long_running_job_name VARCHAR(80)
        , @state               TINYINT      = 1       -- current state
        , @code                VARCHAR(8)   = 'INPUT' -- input
                                                      -- continued
        , @next                VARCHAR(16)  = 'OUTPUT';
    SELECT @state AS state_code, @code AS group_code, @next AS next_code, @long_running_job_name AS job_name;
END;
GO
