using SmartHome.Core.Contracts;
using SmartHome.Core.Events;

namespace SmartHome.Core.Models;

public sealed class SmartHomeHub : IDisposable
{
    private readonly List<Room> _rooms = new();
    private readonly List<ScheduleTask> _scheduleTasks = new();
    private readonly List<Scenario> _scenarios = new();
    private readonly Dictionary<string, double> _baseTemperatures = new();
    private readonly IDeviceRepository? _repository;
    private readonly object _stateLock = new();
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _simulationTask;
    private bool _disposed;

    public SmartHomeHub(IDeviceRepository? repository = null)
    {
        _repository = repository;
        LoadOrInitializeState();
    }

    public event EventHandler<StateChangedEventArgs>? OnStateChanged;
    public event EventHandler<EmergencyAlertEventArgs>? OnEmergencyAlert;

    public IReadOnlyList<Room> Rooms => _rooms;
    public IReadOnlyList<ScheduleTask> ScheduleTasks => _scheduleTasks;
    public IReadOnlyList<Scenario> Scenarios => _scenarios;
    public Guid HouseId { get; private set; }
    public double TotalEnergyKwh { get; private set; }
    public bool IsSecurityArmed { get; private set; }

    public bool ToggleDevice(Guid deviceId)
    {
        lock (_stateLock)
        {
            SmartDevice? device = FindDevice(deviceId);
            if (device is ISwitchable switchable)
            {
                if (switchable.IsOn) switchable.TurnOff();
                else switchable.TurnOn();
            }
            else if (device is SmartLock smartLock)
            {
                if (smartLock.IsLocked) smartLock.Unlock();
                else smartLock.Lock();
                RaiseStateChanged(nameof(SmartLock.IsLocked), null, smartLock.IsLocked);
                SaveStateCore();
            }
            else if (device is SecuritySystem securitySystem)
            {
                if (securitySystem.IsArmed) securitySystem.Disarm();
                else securitySystem.Arm();
                RaiseStateChanged(nameof(SecuritySystem.IsArmed), null, securitySystem.IsArmed);
                RefreshSecurityState();
                SaveStateCore();
            }
            else
            {
                return false;
            }
            return true;
        }
    }

    public bool RenameDevice(Guid deviceId, string name)
    {
        lock (_stateLock)
        {
            SmartDevice? device = FindDevice(deviceId);
            if (device == null) return false;
            device.Rename(name);
            SaveStateCore();
            return true;
        }
    }

    public void SetSecurityArmed(bool isArmed)
    {
        lock (_stateLock)
        {
            for (int i = 0; i < _rooms.Count; i++)
            {
                IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
                for (int j = 0; j < devices.Count; j++)
                {
                    if (devices[j] is SecuritySystem system)
                    {
                        if (isArmed) system.Arm();
                        else system.Disarm();
                    }
                }
            }
            RefreshSecurityState();
            SaveStateCore();
        }
    }

    public bool SetLockState(Guid deviceId, bool isLocked)
    {
        lock (_stateLock)
        {
            SmartDevice? device = FindDevice(deviceId);
            if (device is not SmartLock smartLock) return false;
            if (isLocked) smartLock.Lock();
            else smartLock.Unlock();
            SaveStateCore();
            return true;
        }
    }

    public bool SetThermostatTarget(Guid deviceId, double temperature)
    {
        lock (_stateLock)
        {
            SmartDevice? device = FindDevice(deviceId);
            if (device is not Thermostat thermostat)
            {
                return false;
            }
            thermostat.SetTargetTemperature(temperature);
            return true;
        }
    }

    public bool AddRoom(string name, double baseTemperature = 20)
    {
        lock (_stateLock)
        {
            if (FindRoom(name) != null) return false;
            Room room = new(name);
            _rooms.Add(room);
            _baseTemperatures.Add(room.Name, baseTemperature);
            RaiseStateChanged(nameof(Rooms), null, room);
            SaveStateCore();
            return true;
        }
    }

    public bool RemoveRoom(string name)
    {
        lock (_stateLock)
        {
            for (int i = 0; i < _rooms.Count; i++)
            {
                if (_rooms[i].Name == name)
                {
                    string roomName = _rooms[i].Name;
                    _rooms.RemoveAt(i);
                    _baseTemperatures.Remove(roomName);
                    RaiseStateChanged(nameof(Rooms), roomName, null);
                    SaveStateCore();
                    return true;
                }
            }
            return false;
        }
    }

    public bool AddDevice(string roomName, SmartDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        lock (_stateLock)
        {
            Room? room = FindRoom(roomName);
            if (room == null || FindDevice(device.Id) != null) return false;
            room.AddDevice(device);
            SubscribeDevice(device);
            RaiseStateChanged(nameof(Room.Devices), null, device);
            SaveStateCore();
            return true;
        }
    }

    public bool RemoveDevice(string roomName, Guid deviceId)
    {
        lock (_stateLock)
        {
            Room? room = FindRoom(roomName);
            if (room == null || !room.RemoveDevice(deviceId)) return false;
            RaiseStateChanged(nameof(Room.Devices), deviceId, null);
            SaveStateCore();
            return true;
        }
    }

    public bool AddScenario(string name, ScenarioType type)
    {
        lock (_stateLock)
        {
            for (int i = 0; i < _scenarios.Count; i++)
            {
                if (_scenarios[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
            }
            Scenario scenario = new(name, type);
            _scenarios.Add(scenario);
            RaiseStateChanged(nameof(Scenarios), null, scenario);
            SaveStateCore();
            return true;
        }
    }

    public bool RemoveScenario(Guid scenarioId)
    {
        lock (_stateLock)
        {
            for (int i = 0; i < _scenarios.Count; i++)
            {
                if (_scenarios[i].Id == scenarioId)
                {
                    _scenarios.RemoveAt(i);
                    RaiseStateChanged(nameof(Scenarios), scenarioId, null);
                    SaveStateCore();
                    return true;
                }
            }
            return false;
        }
    }

    public bool RunScenario(Guid scenarioId)
    {
        lock (_stateLock)
        {
            for (int i = 0; i < _scenarios.Count; i++)
            {
                if (_scenarios[i].Id == scenarioId)
                {
                    ExecuteScenarioCore(_scenarios[i]);
                    return true;
                }
            }
            return false;
        }
    }

    public void SimulateIntrusion() => TriggerSensor(SecuritySensorType.Intrusion, "Имитирован взлом дома");

    public SmartDevice? FindDevice(Guid deviceId)
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j].Id == deviceId) return devices[j];
            }
        }
        return null;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_simulationTask != null)
        {
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _simulationTask = RunSimulationAsync(_cancellationTokenSource.Token);
    }

    public async Task StopAsync()
    {
        if (_cancellationTokenSource == null || _simulationTask == null)
        {
            return;
        }

        _cancellationTokenSource.Cancel();
        try
        {
            await _simulationTask;
        }
        catch (OperationCanceledException)
        {
        }
        _cancellationTokenSource.Dispose();
        _cancellationTokenSource = null;
        _simulationTask = null;
        SaveState();
    }

    public void ApplyAwayMode()
    {
        lock (_stateLock)
        {
            ApplyAwayModeCore();
        }
    }

    private void ApplyAwayModeCore()
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                SmartDevice device = devices[j];
                if (device is ISwitchable switchable)
                {
                    switchable.TurnOff();
                }
                if (device is SmartLock smartLock)
                {
                    smartLock.Lock();
                }
                if (device is Thermostat thermostat)
                {
                    thermostat.SetTargetTemperature(18);
                    thermostat.TurnOn();
                }
                if (device is SecuritySystem securitySystem)
                {
                    securitySystem.Arm();
                }
            }
        }
        UpdateSecurityState(true);
    }

    public void ApplyNightMode()
    {
        lock (_stateLock)
        {
            ApplyNightModeCore();
        }
    }

    private void ApplyNightModeCore()
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                SmartDevice device = devices[j];
                if (device is SmartLight light && light.Name.Contains("Основной", StringComparison.OrdinalIgnoreCase))
                {
                    light.TurnOff();
                }
                if (device is Thermostat thermostat)
                {
                    thermostat.SetTargetTemperature(20);
                    thermostat.TurnOn();
                }
                if (device is SecuritySystem securitySystem)
                {
                    securitySystem.Arm();
                }
            }
        }
        UpdateSecurityState(true);
    }

    public void AddScheduleTask(ScheduleTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        lock (_stateLock)
        {
            _scheduleTasks.Add(task);
            RaiseStateChanged(nameof(ScheduleTasks), null, task);
        }
    }

    public void TriggerSensor(SecuritySensorType sensorType, string message)
    {
        lock (_stateLock)
        {
            TriggerSensorCore(sensorType, message);
        }
    }

    private void TriggerSensorCore(SecuritySensorType sensorType, string message)
    {
        SmartDevice? device = FindDeviceBySensorType(sensorType);
        if (device is SecuritySensor sensor)
        {
            sensor.Trigger(message);
        }
    }

    public void ResetSensors()
    {
        lock (_stateLock)
        {
            ResetSensorsCore();
        }
    }

    private void ResetSensorsCore()
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j] is SecuritySensor sensor)
                {
                    sensor.Reset();
                }
            }
        }
    }

    public void SaveState()
    {
        lock (_stateLock)
        {
            SaveStateCore();
        }
    }

    private void SaveStateCore()
    {
        if (_repository == null)
        {
            return;
        }
        _repository.SaveRooms(new List<Room>(_rooms));
        _repository.SaveScheduleTasks(new List<ScheduleTask>(_scheduleTasks));
        _repository.SaveScenarios(new List<Scenario>(_scenarios));
        _repository.SaveTotalEnergyKwh(TotalEnergyKwh);
        _repository.SaveHouseId(HouseId);
    }

    private async Task RunSimulationAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            lock (_stateLock)
            {
                UpdatePhysics();
                ExecuteSchedules();
                SaveStateCore();
            }
        }
    }

    private void UpdatePhysics()
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            Room room = _rooms[i];
            double baseTemperature = _baseTemperatures[room.Name];
            IReadOnlyList<SmartDevice> devices = room.Devices;
            double powerWatts = 0;
            for (int j = 0; j < devices.Count; j++)
            {
                SmartDevice device = devices[j];
                device.UpdateTick();
                if (device is Thermostat thermostat)
                {
                    if (!thermostat.IsHeating && thermostat.CurrentTemperature > baseTemperature)
                    {
                        thermostat.SetCurrentTemperature(Math.Max(baseTemperature, thermostat.CurrentTemperature - 0.1));
                    }
                }
                if (device is IPowerConsumer powerConsumer)
                {
                    powerWatts += powerConsumer.CurrentPowerWatts;
                }
            }
            TotalEnergyKwh += powerWatts * 3 / 3600000;
        }
        RaiseStateChanged(nameof(TotalEnergyKwh), null, TotalEnergyKwh);
    }

    private void ExecuteSchedules()
    {
        DateTime now = DateTime.Now;
        for (int i = 0; i < _scheduleTasks.Count; i++)
        {
            _scheduleTasks[i].TryExecute(now);
        }
    }

    private void LoadOrInitializeState()
    {
        if (_repository != null)
        {
            List<Room> savedRooms = _repository.LoadRooms();
            if (savedRooms.Count > 0)
            {
                for (int i = 0; i < savedRooms.Count; i++)
                {
                    _rooms.Add(savedRooms[i]);
                    _baseTemperatures.Add(savedRooms[i].Name, 20);
                    SubscribeToRoom(savedRooms[i]);
                }
                List<ScheduleTask> savedTasks = _repository.LoadScheduleTasks();
                for (int i = 0; i < savedTasks.Count; i++)
                {
                    _scheduleTasks.Add(savedTasks[i]);
                }
                List<Scenario> savedScenarios = _repository.LoadScenarios();
                for (int i = 0; i < savedScenarios.Count; i++)
                {
                    _scenarios.Add(savedScenarios[i]);
                }
                HouseId = _repository.LoadHouseId();
                if (HouseId == Guid.Empty) HouseId = Guid.NewGuid();
                TotalEnergyKwh = _repository.LoadTotalEnergyKwh();
                RefreshSecurityState();
                return;
            }
        }
        InitializeRooms();
        HouseId = Guid.NewGuid();
        AddDefaultScenarios();
    }

    private void AddDefaultScenarios()
    {
        _scenarios.Add(new Scenario("Я ушёл", ScenarioType.Away));
        _scenarios.Add(new Scenario("Ночь", ScenarioType.Night));
        _scenarios.Add(new Scenario("Имитация взлома", ScenarioType.IntrusionSimulation));
        _scenarios.Add(new Scenario("Имитация протечки", ScenarioType.WaterLeakSimulation));
        _scenarios.Add(new Scenario("Имитация скачка напряжения", ScenarioType.VoltageSpikeSimulation));
    }

    private void InitializeRooms()
    {
        InitializeRoom("Гостиная", 21);
        InitializeRoom("Спальня", 19);
        InitializeRoom("Кухня", 21);
        InitializeRoom("Прихожая", 20);
        Room entrance = _rooms[3];
        entrance.AddDevice(new SmartLock("Входной замок"));
        entrance.AddDevice(new SecuritySystem("Охранная система"));
        entrance.AddDevice(new SecuritySensor("Датчик протечки", SecuritySensorType.WaterLeak));
        entrance.AddDevice(new SecuritySensor("Датчик напряжения", SecuritySensorType.VoltageSpike));
        entrance.AddDevice(new SecuritySensor("Датчик взлома", SecuritySensorType.Intrusion));
        SubscribeToRoom(entrance);
    }

    private void InitializeRoom(string name, double baseTemperature)
    {
        Room room = new(name);
        room.AddDevice(new SmartLight("Основной свет", 60));
        room.AddDevice(new SmartSocket("Умная розетка", 120));
        room.AddDevice(new Thermostat("Термостат", baseTemperature, 1500));
        _rooms.Add(room);
        _baseTemperatures.Add(name, baseTemperature);
        SubscribeToRoom(room);
    }

    private void SubscribeToRoom(Room room)
    {
        IReadOnlyList<SmartDevice> devices = room.Devices;
        for (int i = 0; i < devices.Count; i++) SubscribeDevice(devices[i]);
    }

    private void SubscribeDevice(SmartDevice device)
    {
        device.OnStateChanged += DeviceStateChanged;
        device.OnEmergencyAlert += DeviceEmergencyAlert;
    }

    private Room? FindRoom(string name)
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            if (_rooms[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return _rooms[i];
        }
        return null;
    }

    private void ExecuteScenarioCore(Scenario scenario)
    {
        if (scenario.Type == ScenarioType.Away) ApplyAwayModeCore();
        else if (scenario.Type == ScenarioType.Night) ApplyNightModeCore();
        else if (scenario.Type == ScenarioType.IntrusionSimulation) TriggerSensorCore(SecuritySensorType.Intrusion, "Имитирован взлом дома");
        else if (scenario.Type == ScenarioType.WaterLeakSimulation) TriggerSensorCore(SecuritySensorType.WaterLeak, "Имитирована протечка воды");
        else if (scenario.Type == ScenarioType.VoltageSpikeSimulation) TriggerSensorCore(SecuritySensorType.VoltageSpike, "Имитирован скачок напряжения");
        RaiseStateChanged(nameof(Scenarios), null, scenario);
        SaveStateCore();
    }

    private void DeviceStateChanged(object? sender, StateChangedEventArgs e) => OnStateChanged?.Invoke(sender, e);
    private void DeviceEmergencyAlert(object? sender, EmergencyAlertEventArgs e) => OnEmergencyAlert?.Invoke(sender, e);

    private SmartDevice? FindDeviceBySensorType(SecuritySensorType type)
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j] is SecuritySensor sensor && sensor.SensorType == type)
                {
                    return sensor;
                }
            }
        }
        return null;
    }

    private void UpdateSecurityState(bool value)
    {
        if (IsSecurityArmed == value)
        {
            return;
        }
        bool oldValue = IsSecurityArmed;
        IsSecurityArmed = value;
        RaiseStateChanged(nameof(IsSecurityArmed), oldValue, value);
    }

    private void RefreshSecurityState()
    {
        bool isArmed = false;
        for (int i = 0; i < _rooms.Count; i++)
        {
            IReadOnlyList<SmartDevice> devices = _rooms[i].Devices;
            for (int j = 0; j < devices.Count; j++)
            {
                if (devices[j] is SecuritySystem system && system.IsArmed)
                {
                    isArmed = true;
                    break;
                }
            }
            if (isArmed) break;
        }
        UpdateSecurityState(isArmed);
    }

    private void RaiseStateChanged(string propertyName, object? oldValue, object? newValue)
    {
        OnStateChanged?.Invoke(this, new StateChangedEventArgs(propertyName, oldValue, newValue));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
    }
}
