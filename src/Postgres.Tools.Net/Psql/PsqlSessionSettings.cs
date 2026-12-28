using System.Data;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// The settings of a session, to restore after a script changes them
/// </summary>
internal sealed class PsqlSessionSettings
{
    private readonly int _processId;
    private readonly string _user;
    private readonly string _role;
    private readonly Dictionary<string, string> _values;

    private PsqlSessionSettings(int processId, string user, string role, Dictionary<string, string> values)
    {
        _processId = processId;
        _user = user;
        _role = role;
        _values = values;
    }

    /// <summary>
    /// Reads the settings of a session
    /// </summary>
    public static async Task<PsqlSessionSettings> ReadAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var batch = connection.CreateBatch();
        await using var batchScope = batch.ConfigureAwait(false);
        batch.BatchCommands.Add(new NpgsqlBatchCommand(
            "SELECT session_user::pg_catalog.text, pg_catalog.current_setting('role')"));
        // Those that a session can change
        batch.BatchCommands.Add(new NpgsqlBatchCommand(
            "SELECT name, setting FROM pg_catalog.pg_settings WHERE context IN ('user', 'superuser') AND setting IS NOT NULL"));

        var reader = await batch.ExecuteReaderAsync(ct).ConfigureAwait(false);
        await using var readerScope = reader.ConfigureAwait(false);
        await reader.ReadAsync(ct).ConfigureAwait(false);
        var user = reader.GetString(0);
        var role = reader.GetString(1);
        await reader.NextResultAsync(ct).ConfigureAwait(false);
        var values = new Dictionary<string, string>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            values[reader.GetString(0)] = reader.GetString(1);
        return new PsqlSessionSettings(connection.ProcessID, user, role, values);
    }

    /// <summary>
    /// Restores the settings that have changed
    /// </summary>
    public async Task RestoreAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        // After \connect, the session is a different one. In a failed transaction, settings can't be changed
        if (!connection.FullState.HasFlag(ConnectionState.Open) || connection.ProcessID != _processId || await IsInFailedTransactionAsync().ConfigureAwait(false))
            return;

        // First, since other users might not be able to read or change all settings
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SET SESSION AUTHORIZATION DEFAULT";
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        var current = await ReadAsync(connection, ct).ConfigureAwait(false);
        var batch = connection.CreateBatch();
        await using var batchScope = batch.ConfigureAwait(false);
        if (current._user != _user)
            AddSetting("session_authorization", _user);
        if (current._role != _role)
            AddSetting("role", _role);
        foreach (var (name, value) in _values)
        {
            if (current._values.GetValueOrDefault(name) != value)
                AddSetting(name, value);
        }
        if (batch.BatchCommands.Count > 0)
            await batch.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return;

        void AddSetting(string name, string value) =>
            batch.BatchCommands.Add(new NpgsqlBatchCommand("SELECT pg_catalog.set_config($1, $2, false)")
            {
                Parameters = { new NpgsqlParameter { Value = name }, new NpgsqlParameter { Value = value } }
            });

        async Task<bool> IsInFailedTransactionAsync()
        {
            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT 1";
                await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                return false;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.InFailedSqlTransaction)
            {
                return true;
            }
        }
    }
}
