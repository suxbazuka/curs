using SmartHome.Core.Models;

namespace SmartHome.Core.Contracts;

public interface IDeviceRepository
{
    List<Room> LoadRooms();
    void SaveRooms(List<Room> rooms);
    List<ScheduleTask> LoadScheduleTasks();
    void SaveScheduleTasks(List<ScheduleTask> tasks);
    double LoadTotalEnergyKwh();
    void SaveTotalEnergyKwh(double totalEnergyKwh);
    List<Scenario> LoadScenarios();
    void SaveScenarios(List<Scenario> scenarios);
    Guid LoadHouseId();
    void SaveHouseId(Guid houseId);
}
