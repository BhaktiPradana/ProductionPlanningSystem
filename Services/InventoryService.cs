using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using ProductionPlanningSystem.Models;
using System.Data;

namespace ProductionPlanningSystem.Services
{
    public class InventoryService : IInventoryService
    {
        private readonly string _inventoryConnectionString;
        private readonly ILogger<InventoryService> _logger;

        public InventoryService(IConfiguration configuration, ILogger<InventoryService> logger)
        {
            _inventoryConnectionString = configuration.GetConnectionString("InventoryConnection") ??
                                         throw new ArgumentNullException("InventoryConnection");
            _logger = logger;
        }

        public async Task<List<ProjectComponentRequirement>> CheckKittingStatus(string itemNo, decimal planningQuantity)
        {

            if (string.IsNullOrWhiteSpace(itemNo)) return CreateUnregisteredResponse("INVALID ITEM NO");
            if (planningQuantity <= 0) return new List<ProjectComponentRequirement>();

            using var connection = new SqlConnection(_inventoryConnectionString);

            try
            {

                string sql = @"
                    WITH ComponentStock AS (
                        SELECT
                            MPN.ComponentID,
                            SUM(ISNULL(Loc.Quantity, 0)) AS TotalAvailableStock
                        FROM ComponentMPNs MPN
                        LEFT JOIN ComponentMPNLocation Loc ON MPN.MPNID = Loc.MPNID
                        GROUP BY MPN.ComponentID
                    )
                    SELECT
                        C.ComponentName,
                        ISNULL((SELECT TOP 1 MPN.MPN FROM ComponentMPNs MPN WHERE MPN.ComponentID = C.ComponentID), 'N/A') AS MPN,
                        ISNULL(PC.MinimumQty, 0) AS RequiredQtyPerUnit,
                        CAST(ISNULL(PC.MinimumQty, 0) * @PlanningQuantity AS DECIMAL(18, 2)) AS TotalRequiredQty,
                        ISNULL(CS.TotalAvailableStock, 0) AS AvailableStock
                    FROM Projects P
                    INNER JOIN ProjectComponent PC ON P.ProjectID = PC.ProjectID
                    INNER JOIN Components C ON PC.ComponentID = C.ComponentID
                    LEFT JOIN ComponentStock CS ON C.ComponentID = CS.ComponentID
                    WHERE P.ProjectModel = @ItemNo";

                var results = (await connection.QueryAsync<ProjectComponentRequirement>(
                    sql,
                    new { ItemNo = itemNo, PlanningQuantity = planningQuantity },
                    commandTimeout: 30
                )).ToList();

                if (!results.Any())
                {
                    _logger.LogWarning("ProjectModel {ItemNo} tidak terdaftar di Inventory DB.", itemNo);
                    return CreateUnregisteredResponse(itemNo);
                }

                foreach (var req in results)
                {
                    req.ShortageQty = req.TotalRequiredQty > req.AvailableStock
                                      ? req.TotalRequiredQty - req.AvailableStock
                                      : 0;
                }

                return results;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "Database error saat CheckKittingStatus untuk {ItemNo}", itemNo);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error saat CheckKittingStatus untuk {ItemNo}", itemNo);
                return CreateUnregisteredResponse("SYSTEM ERROR");
            }
        }

        private List<ProjectComponentRequirement> CreateUnregisteredResponse(string itemNo)
        {
            return new List<ProjectComponentRequirement> {
                new ProjectComponentRequirement {
                    ComponentName = "DATA TIDAK DITEMUKAN",
                    MPN = $"MODEL: {itemNo}",
                    ShortageQty = 1,
                    TotalRequiredQty = 0,
                    AvailableStock = 0
                }
            };
        }
    }
}
