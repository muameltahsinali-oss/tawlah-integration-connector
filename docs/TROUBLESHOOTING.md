# Troubleshooting

## Service won't start

- Verify .NET 8 runtime installed
- Check `logs/tic-*.log` under `%ProgramData%\Tawlah\TIC\`
- Run Tray wizard to ensure configuration saved
- Confirm Windows Service account has SQL access

## API authentication failures

- Regenerate connector token: `POST /api/connector/v1/installations/{id}/rotate-token`
- Ensure header format: `Authorization: Connector <token>`
- Verify `menu_id` in settings matches installation

## Orders not appearing in Speedo

1. Tray → Compatibility Report — confirm execution path not `Blocked`
2. Check queue depth — stuck items indicate mapping/SQL errors
3. Review `connector_order_events` on Tawlah backend for `failed` events
4. Enable dry run to test SQL without committing

## Pusher disconnected

Connector automatically falls back to HTTP polling every 8 seconds. Configure `PusherKey` and `PusherCluster` in settings for realtime.

## Queue stuck

Inspect `queue.db` table `queue_items` for `DeadLetter` status. Fix root cause, then delete row and replay order from Tawlah dashboard if needed.

## IPC / Tray shows "Service unavailable"

Start `TawlahIntegrationConnector` Windows Service. Tray communicates via named pipe `Tawlah.TIC.IPC`.
