using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProSolutionAPI2   .Interfaces;
using ProSolutionAPI2.Models;

namespace ProSolutionAPI2.Controllers
{
    [ApiController]
    [Route("[controller]")]
    [Authorize]
    public class CourseMarketingDataController : ControllerBase
    {
        private readonly ICourseMarketingData _apiService;

        public CourseMarketingDataController(ICourseMarketingData apiService)
        {
            _apiService = apiService;
        }

        public IEnumerable<CourseMarketingDataModel>? Records { get; set; }
        public CourseMarketingDataModel? Record { get; set; }

        [HttpGet]
        public async Task<IActionResult> GetAllAsync()
        {
            var records = await _apiService.GetAllAsync(null);
            if (records == null || !records.Any())
                return NotFound("No records available");

            return Ok(records);
        }

        [HttpGet("{recordID}")]
        public async Task<IActionResult> GetAsync(int recordID)
        {
            if (recordID <= 0)
                return BadRequest("Invalid ID Supplied");

            var task = _apiService.GetAsync(null, recordID);
            if (task == null)
                return NotFound("Record Not Found");

            var record = await task;
            if (record == null)
                return NotFound("Record Not Found");

            return Ok(record);      
        }

        [HttpGet("Schema")]
        public async Task<IActionResult> GetSchema()
        {
            var schema = await _apiService.GetSchema();
            if (schema == null || !schema.Any())
                return NotFound("No schema information available");

            return Ok(schema);
        }
    }
}
