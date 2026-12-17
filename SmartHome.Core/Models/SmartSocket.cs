using SmartHome.Core.Contracts;

namespace SmartHome.Core.Models;

public sealed class SmartSocket : SmartDevice, ISwitchable, IPowerConsumer
{
    private double _loadPowerWatts;

    public SmartSocket(string name, double loadPowerWatts) : base(name)
    {
        LoadPowerWatts = loadPowerWatts;
    }

    public double LoadPowerWatts
    {
        get => _loadPowerWatts;
        private set
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Мощность нагрузки не может быть отрицательной.");
            }
            _loadPowerWatts = value;
        }
    }

    public bool IsOn => IsEnabled;
    public double CurrentPowerWatts => IsOn ? LoadPowerWatts : 0;

    public void TurnOn() => IsEnabled = true;
    public void TurnOff() => IsEnabled = false;

    public void SetLoadPower(double watts)
    {
        if (watts < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(watts));
        }

        double oldValue = LoadPowerWatts;
        LoadPowerWatts = watts;
        RaiseStateChanged(nameof(LoadPowerWatts), oldValue, watts);
    }
}
