namespace SmartHome.Core.Models;

public sealed class Room
{
    private string _name = string.Empty;
    private readonly List<SmartDevice> _devices = new();

    public Room(string name)
    {
        Name = name;
    }

    public string Name
    {
        get => _name;
        private set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Название комнаты не может быть пустым.", nameof(value));
            }
            _name = value.Trim();
        }
    }

    public IReadOnlyList<SmartDevice> Devices => _devices;

    public void AddDevice(SmartDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _devices.Add(device);
    }

    public bool RemoveDevice(Guid deviceId)
    {
        for (int i = 0; i < _devices.Count; i++)
        {
            if (_devices[i].Id == deviceId)
            {
                _devices.RemoveAt(i);
                return true;
            }
        }
        return false;
    }
}
