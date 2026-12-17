using Microsoft.Data.Sqlite;
using SmartHome.Core.Contracts;
using SmartHome.Core.Models;

namespace SmartHome.Core.Repositories;

public sealed class SqliteDeviceRepository : IDeviceRepository
{
    private readonly string _connectionString;

    public SqliteDeviceRepository(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Путь к базе данных не может быть пустым.", nameof(databasePath));
        }

        string? directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath
        }.ToString();
        EnsureDatabase();
    }

    public List<Room> LoadRooms()
    {
        List<Room> rooms = new();
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand roomCommand = connection.CreateCommand();
        roomCommand.CommandText = "SELECT Name, BaseTemperature FROM Rooms ORDER BY Id;";
        using SqliteDataReader roomReader = roomCommand.ExecuteReader();
        while (roomReader.Read())
        {
            string roomName = roomReader.GetString(0);
            double baseTemperature = roomReader.GetDouble(1);
            Room room = new(roomName);
            LoadDevices(connection, room, roomName, baseTemperature);
            rooms.Add(room);
        }
        return rooms;
    }

    public void SaveRooms(List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ExecuteNonQuery(connection, transaction, "DELETE FROM Devices;");
        ExecuteNonQuery(connection, transaction, "DELETE FROM Rooms;");
        for (int i = 0; i < rooms.Count; i++)
        {
            Room room = rooms[i];
            double baseTemperature = 20;
            using SqliteCommand roomCommand = connection.CreateCommand();
            roomCommand.Transaction = transaction;
            roomCommand.CommandText = "INSERT INTO Rooms(Name, BaseTemperature) VALUES ($name, $temperature);";
            roomCommand.Parameters.AddWithValue("$name", room.Name);
            roomCommand.Parameters.AddWithValue("$temperature", baseTemperature);
            roomCommand.ExecuteNonQuery();
            IReadOnlyList<SmartDevice> devices = room.Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                SaveDevice(connection, transaction, room.Name, devices[j]);
            }
        }
        transaction.Commit();
    }

    public List<ScheduleTask> LoadScheduleTasks()
    {
        List<ScheduleTask> tasks = new();
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Name, ExecuteAt, IsCompleted FROM ScheduleTasks ORDER BY Id;";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            ScheduleTask task = new(reader.GetString(0), DateTime.Parse(reader.GetString(1)), static () => { });
            if (reader.GetInt32(2) != 0)
            {
                task.TryExecute(DateTime.MaxValue);
            }
            tasks.Add(task);
        }
        return tasks;
    }

    public void SaveScheduleTasks(List<ScheduleTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ExecuteNonQuery(connection, transaction, "DELETE FROM ScheduleTasks;");
        for (int i = 0; i < tasks.Count; i++)
        {
            ScheduleTask task = tasks[i];
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO ScheduleTasks(Name, ExecuteAt, IsCompleted) VALUES ($name, $executeAt, $completed);";
            command.Parameters.AddWithValue("$name", task.Name);
            command.Parameters.AddWithValue("$executeAt", task.ExecuteAt.ToString("O"));
            command.Parameters.AddWithValue("$completed", task.IsCompleted ? 1 : 0);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public List<Scenario> LoadScenarios()
    {
        List<Scenario> scenarios = new();
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Name, ScenarioType FROM Scenarios ORDER BY Id;";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (Enum.TryParse(reader.GetString(1), out ScenarioType type))
            {
                scenarios.Add(new Scenario(reader.GetString(0), type));
            }
        }
        return scenarios;
    }

    public void SaveScenarios(List<Scenario> scenarios)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        ExecuteNonQuery(connection, transaction, "DELETE FROM Scenarios;");
        for (int i = 0; i < scenarios.Count; i++)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO Scenarios(Name, ScenarioType) VALUES ($name, $type);";
            command.Parameters.AddWithValue("$name", scenarios[i].Name);
            command.Parameters.AddWithValue("$type", scenarios[i].Type.ToString());
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public Guid LoadHouseId()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT ValueText FROM SettingsText WHERE Name = 'HouseId';";
        string? value = command.ExecuteScalar()?.ToString();
        return Guid.TryParse(value, out Guid houseId) ? houseId : Guid.Empty;
    }

    public void SaveHouseId(Guid houseId)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO SettingsText(Name, ValueText) VALUES ('HouseId', $value) ON CONFLICT(Name) DO UPDATE SET ValueText = excluded.ValueText;";
        command.Parameters.AddWithValue("$value", houseId.ToString());
        command.ExecuteNonQuery();
    }

    public double LoadTotalEnergyKwh()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Settings WHERE Name = 'TotalEnergyKwh';";
        object? value = command.ExecuteScalar();
        return value == null || value == DBNull.Value ? 0 : Convert.ToDouble(value);
    }

    public void SaveTotalEnergyKwh(double totalEnergyKwh)
    {
        if (totalEnergyKwh < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalEnergyKwh));
        }
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Settings(Name, Value) VALUES ('TotalEnergyKwh', $value) ON CONFLICT(Name) DO UPDATE SET Value = excluded.Value;";
        command.Parameters.AddWithValue("$value", totalEnergyKwh);
        command.ExecuteNonQuery();
    }

    private void EnsureDatabase()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = @"
CREATE TABLE IF NOT EXISTS Rooms (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL UNIQUE, BaseTemperature REAL NOT NULL);
CREATE TABLE IF NOT EXISTS Devices (Id TEXT PRIMARY KEY, RoomName TEXT NOT NULL, DeviceType TEXT NOT NULL, Name TEXT NOT NULL, IsEnabled INTEGER NOT NULL, Value1 REAL NOT NULL, Value2 REAL NOT NULL, Value3 TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS ScheduleTasks (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ExecuteAt TEXT NOT NULL, IsCompleted INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS Scenarios (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ScenarioType TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS Settings (Name TEXT PRIMARY KEY, Value REAL NOT NULL);
CREATE TABLE IF NOT EXISTS SettingsText (Name TEXT PRIMARY KEY, ValueText TEXT NOT NULL);";
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenConnection()
    {
        SqliteConnection connection = new(_connectionString);
        connection.Open();
        return connection;
    }

    private static void ExecuteNonQuery(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void SaveDevice(SqliteConnection connection, SqliteTransaction transaction, string roomName, SmartDevice device)
    {
        string type = device.GetType().Name;
        double value1 = 0;
        double value2 = 0;
        string value3 = string.Empty;
        if (device is SmartLight light) value1 = light.NominalPowerWatts;
        if (device is SmartSocket socket) value1 = socket.LoadPowerWatts;
        if (device is Thermostat thermostat) { value1 = thermostat.CurrentTemperature; value2 = thermostat.TargetTemperature; }
        if (device is SmartLock smartLock) value1 = smartLock.IsLocked ? 1 : 0;
        if (device is SecuritySystem securitySystem) value1 = securitySystem.IsArmed ? 1 : 0;
        if (device is SecuritySensor sensor)
        {
            value1 = sensor.IsTriggered ? 1 : 0;
            value3 = sensor.SensorType.ToString();
        }
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO Devices(Id, RoomName, DeviceType, Name, IsEnabled, Value1, Value2, Value3) VALUES ($id, $room, $type, $name, $enabled, $value1, $value2, $value3);";
        command.Parameters.AddWithValue("$id", device.Id.ToString());
        command.Parameters.AddWithValue("$room", roomName);
        command.Parameters.AddWithValue("$type", type);
        command.Parameters.AddWithValue("$name", device.Name);
        command.Parameters.AddWithValue("$enabled", device.IsEnabled ? 1 : 0);
        command.Parameters.AddWithValue("$value1", value1);
        command.Parameters.AddWithValue("$value2", value2);
        command.Parameters.AddWithValue("$value3", value3);
        command.ExecuteNonQuery();
    }

    private static void LoadDevices(SqliteConnection connection, Room room, string roomName, double baseTemperature)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Id, DeviceType, Name, IsEnabled, Value1, Value2, Value3 FROM Devices WHERE RoomName = $room ORDER BY rowid;";
        command.Parameters.AddWithValue("$room", roomName);
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            SmartDevice? device = CreateDevice(reader.GetString(1), reader.GetString(2), reader.GetDouble(4), reader.GetDouble(5), reader.GetString(6), baseTemperature);
            if (device == null) continue;
            if (Guid.TryParse(reader.GetString(0), out Guid deviceId)) device.RestoreId(deviceId);
            if (reader.GetInt32(3) != 0)
            {
                if (device is ISwitchable switchable) switchable.TurnOn();
                if (device is SecuritySystem securitySystem) securitySystem.Arm();
            }
            if (device is SmartLock smartLock)
            {
                if (reader.GetDouble(4) != 0) smartLock.Lock();
                else smartLock.Unlock();
            }
            if (device is SecuritySensor sensor) sensor.RestoreTriggered(reader.GetDouble(4) != 0);
            room.AddDevice(device);
        }
    }

    private static SmartDevice? CreateDevice(string type, string name, double value1, double value2, string value3, double baseTemperature)
    {
        if (type == nameof(SmartLight)) return new SmartLight(name, value1);
        if (type == nameof(SmartSocket)) return new SmartSocket(name, value1);
        if (type == nameof(Thermostat)) { Thermostat thermostat = new(name, value1, 1500); thermostat.SetTargetTemperature(value2); return thermostat; }
        if (type == nameof(SmartLock)) return new SmartLock(name);
        if (type == nameof(SecuritySystem)) return new SecuritySystem(name);
        if (type == nameof(SecuritySensor))
        {
            SecuritySensorType sensorType = SecuritySensorType.WaterLeak;
            Enum.TryParse(value3, out sensorType);
            return new SecuritySensor(name, sensorType);
        }
        return null;
    }
}
