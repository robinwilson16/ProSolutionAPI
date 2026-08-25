using Microsoft.EntityFrameworkCore;
using ProSolutionAPI2.Data;
using ProSolutionAPI2.Interfaces;
using ProSolutionAPI2.Models;
using System.Data.Common;

namespace ProSolutionAPI.Services
{
    public class CourseMarketingDataService : ICourseMarketingData
    {
        private readonly MISDbContext? _context;
        private readonly IConfiguration? _configuration;
        private readonly ILogger<CourseMarketingDataService>? _logger;

        public List<CourseMarketingDataModel>? CourseMarketingRecords { get; set; }
        public CourseMarketingDataModel? CourseMarketingRecord { get; set; }

        public CourseMarketingDataService(
            MISDbContext? context,
            IConfiguration? configuration,
            ILogger<CourseMarketingDataService>? logger)
        {
            _context = context;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<List<CourseMarketingDataModel>?> GetAllAsync(string? academicYearID)
        {
            FormattableString sql = null!;

            if (academicYearID == null)
            {
                SettingsModel settingsModel = new SettingsModel();
                settingsModel = _configuration?.GetSection("Settings").Get<SettingsModel>() ?? new SettingsModel();
                academicYearID = settingsModel.AcademicYearID;
            }

            if (_context == null)
            {
                _logger?.LogError("Database context is not initialized.");
                return null;
            }
            else
            {
                try
                {
                    if (academicYearID != null)
                    {
                        sql = $@"
                    EXEC SPR_WEB_CourseMarketingData
                        @AcademicYear = {academicYearID}";

                        CourseMarketingRecords = await _context.CourseMarketingData
                            .FromSqlInterpolated(sql)
                            //.AsNoTracking()
                            .ToListAsync();
                    }
                    else
                    {
                        _logger?.LogError("AcademicYearID was not provided and a default value cannot be retrieved from appsettings.json. Specify a year or update appsettings.json with a default.");
                        return null;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, $"Error getting Course Marketing Data (AcademicYear: {academicYearID})");
                    throw; // let the middleware return a formatted response
                }
            }

            return CourseMarketingRecords;
        }

        public async Task<CourseMarketingDataModel?> GetAsync(string? academicYearID, int? recordID)
        {
            FormattableString sql = null!;

            if (academicYearID == null)
            {
                SettingsModel settingsModel = new SettingsModel();
                settingsModel = _configuration?.GetSection("Settings").Get<SettingsModel>() ?? new SettingsModel();
                academicYearID = settingsModel.AcademicYearID;
            }

            if (_context == null)
            {
                _logger?.LogError("Database context is not initialized.");
                return null;
            }
            else
            {
                try
                {
                    if (academicYearID != null)
                    {
                        sql = $@"
                    EXEC SPR_WEB_CourseMarketingData
                        @AcademicYear = {academicYearID}";

                        CourseMarketingRecord = _context.CourseMarketingData
                            .FromSqlInterpolated(sql)
                            //.AsNoTracking()
                            .AsEnumerable()
                            .Where<CourseMarketingDataModel>(x => x.CourseInformationID == recordID)
                            .FirstOrDefault();
                    }
                    else
                    {
                        _logger?.LogError("AcademicYearID was not provided and a default value cannot be retrieved from appsettings.json. Specify a year or update appsettings.json with a default.");
                        return null;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, $"Error getting Course Marketing Data (AcademicYear: {academicYearID})");
                    throw; // let the middleware return a formatted response
                }
            }

            return CourseMarketingRecord;
        }

        public async Task<List<SchemaModel>?> GetSchema()
        {
            string? academicYearID;

            SettingsModel settingsModel = new SettingsModel();
            settingsModel = _configuration?.GetSection("Settings").Get<SettingsModel>() ?? new SettingsModel();
            academicYearID = settingsModel.AcademicYearID;

            List<SchemaModel>? schemaList = new List<SchemaModel>();

            var conn = _context?.Database.GetDbConnection();

            if (conn == null)
            {
                _logger?.LogError("Database connection is not initialized.");
                return null;
            }
            else
            {
                try
                {
                    await conn.OpenAsync();

                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SPR_WEB_CourseMarketingData";
                    cmd.CommandType = System.Data.CommandType.StoredProcedure;

                    var p1 = cmd.CreateParameter(); p1.ParameterName = "@AcademicYear"; p1.Value = academicYearID; cmd.Parameters.Add(p1);

                    using var reader = await cmd.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow);
                    var cols = reader.GetColumnSchema();
                    foreach (var c in cols)
                    {
                        _logger?.LogInformation("ColumnOrdinal={Ordinal}, ColumnName={Name}, DataTypeName={TypeName}, DataType={ClrType}",
                            c.ColumnOrdinal, c.ColumnName, c.DataTypeName, c.DataType);
                        schemaList.Add(new SchemaModel
                        {
                            ColumnOrdinal = c.ColumnOrdinal,
                            ColumnName = c.ColumnName,
                            DataTypeName = c.DataTypeName,
                            DataType = c.DataType?.ToString()
                        });
                    }
                }
                finally
                {
                    await conn.CloseAsync();
                }
            }

            return schemaList;
        }
    }
}
