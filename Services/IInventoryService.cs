using ProductionPlanningSystem.Models;

namespace ProductionPlanningSystem.Services
{
    public interface IInventoryService
    {
        Task<List<ProjectComponentRequirement>> CheckKittingStatus(string itemNo, decimal planningQuantity);
    }
}
