CREATE VIEW dbo.queue_view
AS
	SELECT entry_id, schedule_name, created_date, archive_date, total_value, batch_label, updated_flags, status_code
		, display_name AS owner_name
	FROM dbo.entries;
GO
