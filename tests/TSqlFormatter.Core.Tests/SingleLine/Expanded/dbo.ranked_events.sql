CREATE VIEW dbo.ranked_events
AS
    SELECT
        ev.event_id
        , ROW_NUMBER() OVER
        (
            PARTITION BY ev.region, ev.source_id, ev.session_no, ev.kind
            ORDER BY ev.created_at DESC, ev.priority DESC, ev.event_id ASC
        ) AS rn
    FROM dbo.events AS ev;
GO
