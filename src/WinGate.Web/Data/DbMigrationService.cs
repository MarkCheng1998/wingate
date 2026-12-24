using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace WinGate.Web.Data;

/// <summary>
/// 轻量幂等迁移器。替代 Program.cs 中散落的 try-catch ALTER TABLE：
/// - 用 __SchemaMigrations 表记录已应用版本，不再每次启动盲目执行；
/// - 按 provider 生成正确的列类型（SQLite / SQL Server）；
/// - 只忽略「列已存在」这类无害错误，其它失败记录日志并抛出，避免静默带病启动。
/// </summary>
public static class DbMigrationService
{
    private const string HistoryTable = "__SchemaMigrations";

    private sealed record Migration(string Id, string SqliteSql, string SqlServerSql);

    // 按版本顺序排列。新增列时在此追加即可，Id 必须唯一且不可复用。
    private static readonly Migration[] Migrations =
    {
        new("001_users_failed_login_attempts",
            "ALTER TABLE Users ADD COLUMN FailedLoginAttempts INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Users ADD FailedLoginAttempts INT NOT NULL DEFAULT 0"),
        new("002_users_lockout_end",
            "ALTER TABLE Users ADD COLUMN LockoutEnd TEXT NULL",
            "ALTER TABLE Users ADD LockoutEnd DATETIME2 NULL"),
        new("003_rds_servers_farm_id",
            "ALTER TABLE RdsServers ADD COLUMN FarmId TEXT NULL",
            "ALTER TABLE RdsServers ADD FarmId NVARCHAR(64) NULL"),
        new("004_rds_servers_weight",
            "ALTER TABLE RdsServers ADD COLUMN Weight INTEGER NOT NULL DEFAULT 1",
            "ALTER TABLE RdsServers ADD Weight INT NOT NULL DEFAULT 1"),
        new("005_published_apps_server_id",
            "ALTER TABLE PublishedApps ADD COLUMN ServerId TEXT NULL",
            "ALTER TABLE PublishedApps ADD ServerId NVARCHAR(64) NULL"),
        new("006_published_apps_remote_app_program",
            "ALTER TABLE PublishedApps ADD COLUMN RemoteAppProgram TEXT NOT NULL DEFAULT ''",
            "ALTER TABLE PublishedApps ADD RemoteAppProgram NVARCHAR(512) NOT NULL DEFAULT ''"),
        new("007_published_apps_working_directory",
            "ALTER TABLE PublishedApps ADD COLUMN WorkingDirectory TEXT NULL",
            "ALTER TABLE PublishedApps ADD WorkingDirectory NVARCHAR(512) NULL"),
        new("008_users_two_factor_enabled",
            "ALTER TABLE Users ADD COLUMN TwoFactorEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Users ADD TwoFactorEnabled BIT NOT NULL DEFAULT 0"),
        new("009_users_totp_secret",
            "ALTER TABLE Users ADD COLUMN TotpSecret TEXT NULL",
            "ALTER TABLE Users ADD TotpSecret NVARCHAR(256) NULL"),
        new("010_users_two_factor_method",
            "ALTER TABLE Users ADD COLUMN TwoFactorMethod TEXT NULL",
            "ALTER TABLE Users ADD TwoFactorMethod NVARCHAR(32) NULL"),
        new("011_users_two_factor_verified",
            "ALTER TABLE Users ADD COLUMN TwoFactorVerified INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE Users ADD TwoFactorVerified BIT NOT NULL DEFAULT 0"),
        new("012_rds_sessions_printing_enabled",
            "ALTER TABLE RdsSessions ADD COLUMN PrintingEnabled INTEGER NOT NULL DEFAULT 0",
            "ALTER TABLE RdsSessions ADD PrintingEnabled BIT NOT NULL DEFAULT 0"),
        new("013_rds_sessions_printer_name",
            "ALTER TABLE RdsSessions ADD COLUMN PrinterName TEXT NULL",
            "ALTER TABLE RdsSessions ADD PrinterName NVARCHAR(256) NULL"),
        new("014_rds_sessions_connection_id",
            "ALTER TABLE RdsSessions ADD COLUMN ConnectionId TEXT NULL",
            "ALTER TABLE RdsSessions ADD ConnectionId NVARCHAR(128) NULL"),
        new("015_rds_sessions_last_seen_at",
            "ALTER TABLE RdsSessions ADD COLUMN LastSeenAt TEXT NULL",
            "ALTER TABLE RdsSessions ADD LastSeenAt DATETIME2 NULL"),
        new("016_email_verification_codes",
            "CREATE TABLE IF NOT EXISTS EmailVerificationCodes (Id TEXT NOT NULL PRIMARY KEY, UserId TEXT NOT NULL, CodeHash TEXT NOT NULL, ExpiresAt TEXT NOT NULL, CreatedAt TEXT NOT NULL, Attempts INTEGER NOT NULL DEFAULT 0)",
            "IF OBJECT_ID(N'EmailVerificationCodes', N'U') IS NULL CREATE TABLE EmailVerificationCodes (Id NVARCHAR(64) NOT NULL PRIMARY KEY, UserId NVARCHAR(64) NOT NULL, CodeHash NVARCHAR(128) NOT NULL, ExpiresAt DATETIME2 NOT NULL, CreatedAt DATETIME2 NOT NULL, Attempts INT NOT NULL DEFAULT 0)")
    };

    private static readonly object _applyLock = new();

    public static void Apply(AppDbContext db, ILogger logger)
    {
        // 集成测试中多个 WebApplicationFactory 可能并发启动，
        // 迁移必须串行执行，否则 __SchemaMigrations 主键会冲突。
        lock (_applyLock) ApplyCore(db, logger);
    }

    private static void ApplyCore(AppDbContext db, ILogger logger)
    {
        // 集成测试使用 InMemory provider，不支持原始 SQL，直接跳过。
        var provider = db.Database.ProviderName ?? string.Empty;
        if (provider.Contains("InMemory", StringComparison.OrdinalIgnoreCase)) return;

        var isSqlite = provider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase);
        db.Database.EnsureCreated();

        var conn = db.Database.GetDbConnection();
        var openedHere = conn.State != ConnectionState.Open;
        if (openedHere) conn.Open();

        try
        {
            EnsureHistoryTable(conn, isSqlite);
            var applied = LoadApplied(conn);
            // 迁移脚本写于模型改名前（RdsServers/RdsSessions），当前 EF 表名是
            // Servers/Sessions。按实际库表归一化，兼容新旧两种部署。
            var tableNames = LoadTableNames(conn, isSqlite);

            foreach (var migration in Migrations)
            {
                if (applied.Contains(migration.Id)) continue;

                var sql = NormalizeTableNames(
                    isSqlite ? migration.SqliteSql : migration.SqlServerSql,
                    tableNames);
                try
                {
                    Execute(conn, sql);
                }
                catch (DbException ex) when (IsColumnAlreadyExists(ex.Message))
                {
                    // 旧库可能已由运维手工加列：标记已应用，避免每次启动重试。
                    logger.LogInformation("迁移 {Id} 的列已存在，跳过：{Message}", migration.Id, ex.Message);
                }
                catch (Exception ex)
                {
                    // 不再静默吞掉权限/磁盘/语法错误。
                    logger.LogError(ex, "数据库迁移 {Id} 失败，启动中止", migration.Id);
                    throw;
                }

                MarkApplied(conn, migration.Id);
                applied.Add(migration.Id);
                logger.LogInformation("已应用数据库迁移 {Id}", migration.Id);
            }
        }
        finally
        {
            if (openedHere) conn.Close();
        }
    }

    private static HashSet<string> LoadTableNames(DbConnection conn, bool isSqlite)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = isSqlite
            ? "SELECT name FROM sqlite_master WHERE type = 'table'"
            : "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    private static string NormalizeTableNames(string sql, HashSet<string> tables)
    {
        var servers = tables.Contains("Servers") ? "Servers" : "RdsServers";
        var sessions = tables.Contains("Sessions") ? "Sessions" : "RdsSessions";
        return sql
            .Replace("RdsServers", servers, StringComparison.OrdinalIgnoreCase)
            .Replace("RdsSessions", sessions, StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureHistoryTable(DbConnection conn, bool isSqlite)
    {
        var sql = isSqlite
            ? $"CREATE TABLE IF NOT EXISTS {HistoryTable} (Id TEXT PRIMARY KEY, AppliedAt TEXT NOT NULL)"
            : $"IF OBJECT_ID(N'{HistoryTable}', N'U') IS NULL " +
              $"CREATE TABLE {HistoryTable} (Id NVARCHAR(200) PRIMARY KEY, AppliedAt DATETIME2 NOT NULL)";
        Execute(conn, sql);
    }

    private static HashSet<string> LoadApplied(DbConnection conn)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT Id FROM {HistoryTable}";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    private static void MarkApplied(DbConnection conn, string id)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"INSERT INTO {HistoryTable} (Id, AppliedAt) VALUES (@id, @at)";
        AddParam(cmd, "@id", id);
        AddParam(cmd, "@at", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private static void Execute(DbConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void AddParam(DbCommand cmd, string name, string value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }

    private static bool IsColumnAlreadyExists(string message) =>
        message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("already exists", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("must be unique", StringComparison.OrdinalIgnoreCase);
}
