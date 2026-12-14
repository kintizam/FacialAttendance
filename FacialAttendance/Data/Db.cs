using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;

namespace FacialAttendance.Data
{
    // ═══════════════════════════════════════════════════════════════════════
    //  Db.cs  —  The single entry point for database access.
    //  All commands are created here so the 15-second timeout is uniform.
    //  ColumnTypeProbe lets the repositories work regardless of whether the
    //  legacy columns are int / varchar / time / datetime.
    // ═══════════════════════════════════════════════════════════════════════
    public static class Db
    {
        private const int CommandTimeoutSeconds = 15;

        public static SqlConnection Open()
        {
            return DatabaseHelper.OpenConnection();
        }

        public static SqlCommand CreateCommand(SqlConnection connection, string sql)
        {
            var cmd = new SqlCommand(sql, connection);
            cmd.CommandTimeout = CommandTimeoutSeconds;
            return cmd;
        }

        /// <summary>Adds a parameter with an explicit SQL type and value.</summary>
        public static SqlParameter Add(SqlCommand cmd, string name, SqlDbType type, object value, int size = 0)
        {
            var p = size > 0
                ? cmd.Parameters.Add(name, type, size)
                : cmd.Parameters.Add(name, type);
            p.Value = value ?? DBNull.Value;
            return p;
        }

        // ── Column type probe (R5 / §5.3) ───────────────────────────────────
        public static class ColumnTypeProbe
        {
            private static readonly ConcurrentDictionary<string, string> Cache =
                new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Returns the DATA_TYPE of table.column, or null when it
            /// does not exist. The result is cached once per column.</summary>
            public static string Get(string table, string column)
            {
                if (string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(column))
                    return null;

                var key = table + "|" + column;
                string cached;
                if (Cache.TryGetValue(key, out cached)) return cached;

                string type = null;
                try
                {
                    const string sql = @"
                        SELECT DATA_TYPE
                        FROM   INFORMATION_SCHEMA.COLUMNS
                        WHERE  TABLE_NAME = @t AND COLUMN_NAME = @c";

                    using (var conn = Open())
                    using (var cmd = CreateCommand(conn, sql))
                    {
                        Add(cmd, "@t", SqlDbType.NVarChar, table, 128);
                        Add(cmd, "@c", SqlDbType.NVarChar, column, 128);
                        var value = cmd.ExecuteScalar();
                        if (value != null && value != DBNull.Value)
                        {
                            type = Convert.ToString(value, CultureInfo.InvariantCulture)
                                          .Trim().ToLowerInvariant();
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Db.ColumnTypeProbe.Get(" + table + "." + column + ")", ex);
                    return null;
                }

                if (!string.IsNullOrEmpty(type))
                {
                    Cache[key] = type;
                }
                return type;
            }

            public static bool Exists(string table, string column)
            {
                return !string.IsNullOrEmpty(Get(table, column));
            }
        }

        // ── Type classification ─────────────────────────────────────────────
        public static bool IsIntegerType(string type)
        {
            switch ((type ?? string.Empty).ToLowerInvariant())
            {
                case "int":
                case "bigint":
                case "smallint":
                case "tinyint":
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsCharacterType(string type)
        {
            switch ((type ?? string.Empty).ToLowerInvariant())
            {
                case "char":
                case "varchar":
                case "nchar":
                case "nvarchar":
                case "text":
                case "ntext":
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsTimeType(string type)
        {
            return string.Equals((type ?? string.Empty).Trim(), "time", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsDateTimeType(string type)
        {
            switch ((type ?? string.Empty).ToLowerInvariant())
            {
                case "datetime":
                case "datetime2":
                case "smalldatetime":
                    return true;
                default:
                    return false;
            }
        }

        // ── Type-aware binding helpers ──────────────────────────────────────
        /// <summary>Binds an employee code to @name using the real column type.
        /// Returns false when the column is numeric and the code is not.</summary>
        public static bool TryBindEmpCode(SqlCommand cmd, string name,
                                          string table, string column, string empCode)
        {
            var type = ColumnTypeProbe.Get(table, column);
            var code = (empCode ?? string.Empty).Trim();

            if (IsIntegerType(type))
            {
                int numeric;
                if (!int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out numeric))
                    return false;

                Add(cmd, name, SqlDbType.Int, numeric);
                return true;
            }

            Add(cmd, name, SqlDbType.NVarChar, code, 50);
            return true;
        }

        /// <summary>Binds a date/time-of-day value using the real column type.</summary>
        public static void BindMoment(SqlCommand cmd, string name,
                                      string table, string column, DateTime value)
        {
            var type = ColumnTypeProbe.Get(table, column);

            if (IsTimeType(type))
            {
                Add(cmd, name, SqlDbType.Time, value.TimeOfDay);
            }
            else if (IsDateTimeType(type))
            {
                Add(cmd, name, SqlDbType.DateTime, value);
            }
            else
            {
                Add(cmd, name, SqlDbType.NVarChar,
                    value.ToString("HH:mm:ss", CultureInfo.InvariantCulture), 20);
            }
        }

        /// <summary>Binds the "blank" check-out value. Character columns get an
        /// empty string; every other type gets DBNull.</summary>
        public static void BindBlankMoment(SqlCommand cmd, string name,
                                           string table, string column)
        {
            var type = ColumnTypeProbe.Get(table, column);
            if (IsCharacterType(type))
            {
                Add(cmd, name, SqlDbType.NVarChar, string.Empty, 20);
            }
            else
            {
                Add(cmd, name, SqlDbType.NVarChar, DBNull.Value, 20);
            }
        }

        /// <summary>Formats a stored Time_In / Time_Out cell as HH:mm:ss text.
        /// Returns null when the value is NULL or blank.</summary>
        public static string ReadMoment(object value)
        {
            if (value == null || value == DBNull.Value) return null;

            if (value is TimeSpan)
            {
                return ((TimeSpan)value).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            }

            if (value is DateTime)
            {
                return ((DateTime)value).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (text == null) return null;
            text = text.Trim();
            return text.Length == 0 ? null : text;
        }

        /// <summary>True when a stored Time_Out means "not checked out yet".
        /// NULL, empty and whitespace all count as blank.</summary>
        public static bool IsBlankMoment(object value)
        {
            return string.IsNullOrWhiteSpace(ReadMoment(value));
        }

        /// <summary>Reads the persisted value of a single column for the given
        /// table (used to keep table/column names out of string concatenation).</summary>
        public static object Scalar(SqlCommand cmd)
        {
            var value = cmd.ExecuteScalar();
            return value == DBNull.Value ? null : value;
        }

        public static List<T> Map<T>(SqlDataReader reader, Func<SqlDataReader, T> map)
        {
            var list = new List<T>();
            while (reader.Read()) list.Add(map(reader));
            return list;
        }
    }
}
