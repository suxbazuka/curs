using SmartHome.Core.Contracts;

namespace SmartHome.Core.Models;

public sealed class SmartLight : SmartDevice, ISwitchable, IPowerConsumer
{
    private double _nominalPowerWatts;

    public SmartLight(string name, double nominalPowerWatts) : base(name)
    {
        NominalPowerWatts = nominalPowerWatts;
    }

    public double NominalPowerWatts
    {
        get => _nominalPowerWatts;
        private set
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Мощность должна быть больше нуля.");
            }
            _nominalPowerWatts = value;
        }
    }

    public bool IsOn => IsEnabled;
    public double CurrentPowerWatts => IsOn ? NominalPowerWatts : 0;

    public void TurnOn() => IsEnabled = true;
    public void TurnOff() => IsEnabled = false;
}
