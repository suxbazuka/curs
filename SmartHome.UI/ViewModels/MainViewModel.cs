using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using SmartHome.Core.Contracts;
using SmartHome.Core.Events;
using SmartHome.Core.Models;

namespace SmartHome.UI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly SmartHomeHub _hub;
    private bool _isAlarmActive;
    private string _alarmMessage = "Система работает штатно";
    private double _totalEnergyKwh;
    private bool _isSecurityArmed;
    private bool _disposed;
    private string _newRoomName = string.Empty;
    private string _newScenarioName = string.Empty;
    private string _newDeviceName = string.Empty;
    private RoomViewModel? _selectedRoom;
    private bool _isDarkMode;

    public MainViewModel(SmartHomeHub hub)
    {
        _hub = hub;
        Rooms = new ObservableCollection<RoomViewModel>();
        Scenarios = new ObservableCollection<ScenarioViewModel>();
        EventLog = new ObservableCollection<string>();
        AwayCommand = new RelayCommand(ApplyAwayMode);
        NightCommand = new RelayCommand(ApplyNightMode);
        LeakCommand = new RelayCommand(TriggerLeak);
        VoltageCommand = new RelayCommand(TriggerVoltageSpike);
        ResetAlarmCommand = new RelayCommand(ResetAlarm);
        IntrusionCommand = new RelayCommand(TriggerIntrusion);
        AddDeviceCommand = new RelayCommand<string>(AddLightToRoom);
        AddSocketCommand = new RelayCommand<string>(AddSocketToRoom);
        AddThermostatCommand = new RelayCommand<string>(AddThermostatToRoom);
        RemoveDeviceCommand = new RelayCommand<string>(RemoveDevice);
        AddRoomCommand = new RelayCommand<string>(AddRoom);
        RemoveRoomCommand = new RelayCommand<string>(RemoveRoom);
        AddScenarioCommand = new RelayCommand<string>(AddScenario);
        RemoveScenarioCommand = new RelayCommand<string>(RemoveScenario);
        RunScenarioCommand = new RelayCommand<string>(RunScenario);
        CopyHouseIdCommand = new RelayCommand(CopyHouseId);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        BuildRoomModels();
        _totalEnergyKwh = hub.TotalEnergyKwh;
        _isSecurityArmed = hub.IsSecurityArmed;
        BuildScenarioModels();
        _hub.OnStateChanged += HubStateChanged;
        _hub.OnEmergencyAlert += HubEmergencyAlert;
        Log("Панель мониторинга запущена");
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<RoomViewModel> Rooms { get; }
    public ObservableCollection<string> EventLog { get; }
    public ICommand AwayCommand { get; }
    public ICommand NightCommand { get; }
    public ICommand LeakCommand { get; }
    public ICommand VoltageCommand { get; }
    public ICommand ResetAlarmCommand { get; }
    public ICommand IntrusionCommand { get; }
    public ICommand AddDeviceCommand { get; }
    public ICommand AddSocketCommand { get; }
    public ICommand AddThermostatCommand { get; }
    public ICommand RemoveDeviceCommand { get; }
    public ICommand AddRoomCommand { get; }
    public ICommand RemoveRoomCommand { get; }
    public ICommand AddScenarioCommand { get; }
    public ICommand RemoveScenarioCommand { get; }
    public ICommand RunScenarioCommand { get; }
    public ICommand CopyHouseIdCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public string NewRoomName { get => _newRoomName; set => SetField(ref _newRoomName, value); }
    public string NewScenarioName { get => _newScenarioName; set => SetField(ref _newScenarioName, value); }
    public string NewDeviceName { get => _newDeviceName; set => SetField(ref _newDeviceName, value); }
    public RoomViewModel? SelectedRoom
    {
        get => _selectedRoom;
        set => SetField(ref _selectedRoom, value);
    }
    public bool IsDarkMode { get => _isDarkMode; private set => SetField(ref _isDarkMode, value); }
    public ObservableCollection<ScenarioViewModel> Scenarios { get; }
    public string HouseId => _hub.HouseId.ToString();

    public double TotalEnergyKwh
    {
        get => _totalEnergyKwh;
        private set => SetField(ref _totalEnergyKwh, value);
    }

    public bool IsSecurityArmed
    {
        get => _isSecurityArmed;
        private set => SetField(ref _isSecurityArmed, value);
    }

    public bool IsAlarmActive
    {
        get => _isAlarmActive;
        private set => SetField(ref _isAlarmActive, value);
    }

    public string AlarmMessage
    {
        get => _alarmMessage;
        private set => SetField(ref _alarmMessage, value);
    }

    public void Start() => _hub.Start();

    public async Task StopAsync() => await _hub.StopAsync();

    private void BuildRoomModels()
    {
        for (int i = 0; i < _hub.Rooms.Count; i++) Rooms.Add(new RoomViewModel(_hub.Rooms[i], this));
        if (Rooms.Count > 0) SelectedRoom = Rooms[0];
    }

    private void BuildScenarioModels()
    {
        for (int i = 0; i < _hub.Scenarios.Count; i++) Scenarios.Add(new ScenarioViewModel(_hub.Scenarios[i], this));
    }

    private void AddRoom(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            if (_hub.AddRoom(name))
            {
                RoomViewModel addedRoom = new(_hub.Rooms[_hub.Rooms.Count - 1], this);
                if (FindRoomViewModel(addedRoom.Name) == null) Rooms.Add(addedRoom);
                SelectedRoom = FindRoomViewModel(addedRoom.Name);
                NewRoomName = string.Empty;
                Log($"Добавлена комната «{name}»");
            }
            else Log($"Комната «{name}» уже существует");
        }
        catch (ArgumentException exception)
        {
            Log($"Не удалось добавить комнату: {exception.Message}");
        }
    }

    private void AddLightToRoom(string roomName)
    {
        AddDeviceToRoom(roomName, new SmartLight(GetNewDeviceName("Новый свет"), 60));
    }

    private void AddSocketToRoom(string roomName)
    {
        AddDeviceToRoom(roomName, new SmartSocket(GetNewDeviceName("Новая розетка"), 100));
    }

    private void AddThermostatToRoom(string roomName)
    {
        AddDeviceToRoom(roomName, new Thermostat(GetNewDeviceName("Новый термостат"), 20, 1500));
    }

    private string GetNewDeviceName(string defaultName)
    {
        string name = string.IsNullOrWhiteSpace(NewDeviceName) ? defaultName : NewDeviceName.Trim();
        NewDeviceName = string.Empty;
        return name;
    }

    private void AddDeviceToRoom(string roomName, SmartDevice device)
    {
        if (_hub.AddDevice(roomName, device))
        {
            RefreshRoomModels();
            Log($"Устройство «{device.Name}» добавлено в комнату «{roomName}»");
        }
    }

    internal void RemoveDevice(string value)
    {
        string[] parts = value.Split('|');
        if (parts.Length == 2 && Guid.TryParse(parts[1], out Guid deviceId) && _hub.RemoveDevice(parts[0], deviceId)) Log("Устройство удалено");
    }

    private void RemoveRoom(string name)
    {
        if (_hub.RemoveRoom(name))
        {
            for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Name == name) { Rooms.RemoveAt(i); break; }
            SelectedRoom = Rooms.Count > 0 ? Rooms[0] : null;
            Log($"Удалена комната «{name}»");
        }
    }

    private void AddScenario(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (_hub.AddScenario(name, ScenarioType.Away))
        {
            Scenarios.Add(new ScenarioViewModel(_hub.Scenarios[_hub.Scenarios.Count - 1], this));
            NewScenarioName = string.Empty;
            Log($"Добавлен сценарий «{name}»");
        }
    }

    private void RemoveScenario(string id)
    {
        if (Guid.TryParse(id, out Guid scenarioId) && _hub.RemoveScenario(scenarioId))
        {
            for (int i = 0; i < Scenarios.Count; i++) if (Scenarios[i].Id == scenarioId) { Scenarios.RemoveAt(i); break; }
            Log("Сценарий удалён");
        }
    }

    private void RunScenario(string id)
    {
        if (Guid.TryParse(id, out Guid scenarioId) && _hub.RunScenario(scenarioId)) Log("Сценарий выполнен");
    }

    private void CopyHouseId()
    {
        Clipboard.SetText(HouseId);
        Log("ID дома скопирован в буфер обмена");
    }

    internal void RenameDevice(DeviceViewModel deviceViewModel, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            if (_hub.RenameDevice(deviceViewModel.Device.Id, name))
            {
                deviceViewModel.Refresh("Name");
                Log($"Устройство переименовано: {name.Trim()}");
            }
        }
        catch (ArgumentException)
        {
            Log("Название устройства не может быть пустым");
        }
    }

    private void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        ApplyTheme(IsDarkMode);
    }

    private static void ApplyTheme(bool dark)
    {
        if (Application.Current.MainWindow == null) return;
        ResourceDictionary resources = Application.Current.MainWindow.Resources;
        resources["WindowBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#151A23" : "#F4F7FB"));
        resources["CardBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#222A36" : "#FFFFFF"));
        resources["SubCardBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#2B3544" : "#F7F9FC"));
        resources["TextBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#E7ECF5" : "#18243A"));
        resources["MutedBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#AAB5C5" : "#71809A"));
        resources["ButtonBrush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dark ? "#354256" : "#E8EEF8"));
    }

    private void RefreshRoomModels()
    {
        for (int i = 0; i < Rooms.Count; i++) Rooms[i].Refresh();
        OnPropertyChanged(nameof(Rooms));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    internal void ToggleDevice(DeviceViewModel deviceViewModel)
    {
        if (_hub.ToggleDevice(deviceViewModel.Device.Id))
        {
            Log($"Устройство «{deviceViewModel.Name}»: {deviceViewModel.Status}");
        }
    }

    internal void SetThermostatTemperature(DeviceViewModel deviceViewModel, string text)
    {
        if (deviceViewModel.Device is not Thermostat thermostat || !double.TryParse(text, out double value))
        {
            return;
        }
        try
        {
            _hub.SetThermostatTarget(deviceViewModel.Device.Id, value);
            Log($"Термостат «{deviceViewModel.Name}»: установлено {value:0.0} °C");
        }
        catch (ArgumentOutOfRangeException)
        {
            Log("Ошибка: температура должна быть от 15 до 30 °C");
        }
    }

    private void ApplyAwayMode()
    {
        _hub.ApplyAwayMode();
        Log("Активирован сценарий «Я ушёл»");
    }

    private void ApplyNightMode()
    {
        _hub.ApplyNightMode();
        Log("Активирован сценарий «Ночь»");
    }

    private void TriggerLeak()
    {
        _hub.TriggerSensor(SecuritySensorType.WaterLeak, "Имитирована протечка воды");
        Log("Имитирована протечка воды");
    }

    private void TriggerVoltageSpike()
    {
        _hub.TriggerSensor(SecuritySensorType.VoltageSpike, "Имитирован скачок напряжения");
        Log("Имитирован скачок напряжения");
    }

    private void TriggerIntrusion()
    {
        _hub.SimulateIntrusion();
        Log("Имитирован взлом");
    }

    private void ResetAlarm()
    {
        _hub.ResetSensors();
        IsAlarmActive = false;
        AlarmMessage = "Система работает штатно";
        Log("Тревога сброшена");
    }

    private void HubStateChanged(object? sender, StateChangedEventArgs e)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            if (e.PropertyName == nameof(SmartHomeHub.TotalEnergyKwh) && e.NewValue is double energy)
            {
                TotalEnergyKwh = energy;
            }
            if (e.PropertyName == nameof(SmartHomeHub.IsSecurityArmed) && e.NewValue is bool armed)
            {
                IsSecurityArmed = armed;
            }
            RefreshDeviceModels(sender as SmartDevice, e.PropertyName);
            RefreshRoomCollection();
            Log($"Изменение состояния: {e.PropertyName}");
        });
    }

    private void HubEmergencyAlert(object? sender, EmergencyAlertEventArgs e)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            IsAlarmActive = true;
            AlarmMessage = e.Message;
            Log($"ТРЕВОГА: {e.Message}");
        });
    }

    private void RefreshDeviceModels(SmartDevice? changedDevice = null, string? propertyName = null)
    {
        for (int i = 0; i < Rooms.Count; i++) Rooms[i].Refresh(changedDevice, propertyName);
    }

    private void RefreshRoomCollection()
    {
        for (int i = Rooms.Count - 1; i >= 0; i--)
        {
            bool exists = false;
            for (int j = 0; j < _hub.Rooms.Count; j++)
            {
                if (Rooms[i].Name == _hub.Rooms[j].Name) { exists = true; break; }
            }
            if (!exists) Rooms.RemoveAt(i);
        }
        for (int i = 0; i < _hub.Rooms.Count; i++)
        {
            if (FindRoomViewModel(_hub.Rooms[i].Name) == null) Rooms.Add(new RoomViewModel(_hub.Rooms[i], this));
        }
        if (SelectedRoom == null && Rooms.Count > 0) SelectedRoom = Rooms[0];
    }

    private RoomViewModel? FindRoomViewModel(string name)
    {
        for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Name == name) return Rooms[i];
        return null;
    }

    public sealed class ScenarioViewModel
    {
        private readonly MainViewModel _owner;
        private readonly Scenario _scenario;
        public ScenarioViewModel(Scenario scenario, MainViewModel owner) { _scenario = scenario; _owner = owner; }
        public Guid Id => _scenario.Id;
        public string Name => _scenario.Name;
        public ICommand RunCommand => new RelayCommand(() => _owner.RunScenario(Id.ToString()));
        public ICommand RemoveCommand => new RelayCommand(() => _owner.RemoveScenario(Id.ToString()));
    }

    internal void Log(string message)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            EventLog.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");
            while (EventLog.Count > 200)
            {
                EventLog.RemoveAt(EventLog.Count - 1);
            }
        });
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hub.OnStateChanged -= HubStateChanged;
        _hub.OnEmergencyAlert -= HubEmergencyAlert;
        _hub.Dispose();
    }
}

public sealed class RoomViewModel : INotifyPropertyChanged
{
    private readonly Room _room;
    private readonly MainViewModel _owner;

    public RoomViewModel(Room room, MainViewModel owner)
    {
        _room = room;
        _owner = owner;
        Devices = new ObservableCollection<DeviceViewModel>();
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name => _room.Name;
    public ObservableCollection<DeviceViewModel> Devices { get; }

    public void Refresh(SmartDevice? changedDevice = null, string? propertyName = null)
    {
        for (int i = Devices.Count - 1; i >= 0; i--)
        {
            bool exists = false;
            for (int j = 0; j < _room.Devices.Count; j++)
            {
                if (_room.Devices[j].Id == Devices[i].Device.Id)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) Devices.RemoveAt(i);
        }
        for (int i = 0; i < _room.Devices.Count; i++)
        {
            SmartDevice device = _room.Devices[i];
            DeviceViewModel? existing = FindDevice(device.Id);
            if (existing == null) Devices.Add(new DeviceViewModel(device, _owner));
            else if (changedDevice == null || ReferenceEquals(changedDevice, device)) existing.Refresh(propertyName);
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Devices)));
    }

    private DeviceViewModel? FindDevice(Guid id)
    {
        for (int i = 0; i < Devices.Count; i++)
        {
            if (Devices[i].Device.Id == id) return Devices[i];
        }
        return null;
    }
}

public sealed class DeviceViewModel : INotifyPropertyChanged
{
    private readonly MainViewModel _owner;
    private string _targetTemperature;
    private string _nameEdit;

    public DeviceViewModel(SmartDevice device, MainViewModel owner)
    {
        Device = device;
        _owner = owner;
        _targetTemperature = device is Thermostat thermostat ? thermostat.TargetTemperature.ToString("0.0") : string.Empty;
        _nameEdit = device.Name;
        ToggleCommand = new RelayCommand(() => _owner.ToggleDevice(this));
        RemoveCommand = new RelayCommand(() => _owner.RemoveDevice($"{FindRoomName()}|{Device.Id}"));
        RenameCommand = new RelayCommand(() => _owner.RenameDevice(this, NameEdit));
        SetTemperatureCommand = new RelayCommand<string>(value => _owner.SetThermostatTemperature(this, value));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public SmartDevice Device { get; }
    public string Name => Device.Name;
    public string NameEdit
    {
        get => _nameEdit;
        set
        {
            if (_nameEdit == value) return;
            _nameEdit = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameEdit)));
        }
    }
    public string TypeName => Device.GetType().Name;
    public bool IsOn => Device is ISwitchable switchable ? switchable.IsOn : Device is SmartLock smartLock ? smartLock.IsLocked : Device is SecuritySystem securitySystem && securitySystem.IsArmed;
    public string Status => Device is Thermostat thermostat ? (thermostat.IsHeating ? "Нагрев" : thermostat.IsOn ? "Ожидание" : "Выключен") : Device is SmartLock lockDevice ? (lockDevice.IsLocked ? "Закрыт" : "Открыт") : Device is SecuritySystem securitySystem ? (securitySystem.IsArmed ? "Охрана включена" : "Охрана выключена") : Device is SecuritySensor sensor ? (sensor.IsTriggered ? "Тревога" : "Норма") : (IsOn ? "Включено" : "Выключено");
    public string PowerText => Device is IPowerConsumer consumer ? $"{consumer.CurrentPowerWatts:0} Вт" : "—";
    public string TemperatureText => Device is Thermostat thermostat ? $"{thermostat.CurrentTemperature:0.0} °C / {thermostat.TargetTemperature:0.0} °C" : "";
    public string TargetTemperature
    {
        get => _targetTemperature;
        set
        {
            if (_targetTemperature == value) return;
            _targetTemperature = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TargetTemperature)));
        }
    }
    public bool IsThermostat => Device is Thermostat;
    public ICommand ToggleCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand SetTemperatureCommand { get; }

    private string FindRoomName()
    {
        for (int i = 0; i < _owner.Rooms.Count; i++)
        {
            for (int j = 0; j < _owner.Rooms[i].Devices.Count; j++)
            {
                if (_owner.Rooms[i].Devices[j].Device.Id == Device.Id) return _owner.Rooms[i].Name;
            }
        }
        return string.Empty;
    }

    public void Refresh(string? propertyName = null)
    {
        if (propertyName == nameof(SmartDevice.Name))
        {
            _nameEdit = Device.Name;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameEdit)));
        }
        if (propertyName == nameof(Thermostat.TargetTemperature) && Device is Thermostat thermostat)
        {
            _targetTemperature = thermostat.TargetTemperature.ToString("0.0");
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TargetTemperature)));
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PowerText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TemperatureText)));
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    public RelayCommand(Action execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute();
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T> _execute;
    public RelayCommand(Action<T> execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute((T)parameter!);
}
