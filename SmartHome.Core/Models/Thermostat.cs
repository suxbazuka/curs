using SmartHome.Core.Contracts;

namespace SmartHome.Core.Models;

public sealed class Thermostat : SmartDevice, ISwitchable, IPowerConsumer
{
    private double _targetTemperature;
    private double _currentTemperature;
    private double _heatingPowerWatts;

    public Thermostat(string name, double currentTemperature, double heatingPowerWatts) : base(name)
    {
        CurrentTemperature = currentTemperature;
        HeatingPowerWatts = heatingPowerWatts;
        TargetTemperature = 20;
    }

    public double TargetTemperature
    {
        get => _targetTemperature;
        private set
        {
            if (value < 15 || value > 30)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Целевая температура должна быть от 15 до 30 °C.");
            }
            _targetTemperature = value;
        }
    }

    public double CurrentTemperature
    {
        get => _currentTemperature;
        private set
        {
            if (value < -50 || value > 60)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            _currentTemperature = value;
        }
    }

    public double HeatingPowerWatts
    {
        get => _heatingPowerWatts;
        private set
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            _heatingPowerWatts = value;
        }
    }

    public bool IsOn => IsEnabled;
    public bool IsHeating => IsOn && CurrentTemperature < TargetTemperature;
    public double CurrentPowerWatts => IsHeating ? HeatingPowerWatts : 0;

    public void TurnOn() => IsEnabled = true;
    public void TurnOff() => IsEnabled = false;

    public void SetTargetTemperature(double temperature)
    {
        if (temperature < 15 || temperature > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(temperature), "Целевая температура должна быть от 15 до 30 °C.");
        }

        double oldValue = TargetTemperature;
        TargetTemperature = temperature;
        RaiseStateChanged(nameof(TargetTemperature), oldValue, temperature);
    }

    public void SetCurrentTemperature(double temperature)
    {
        double oldValue = CurrentTemperature;
        CurrentTemperature = temperature;
        RaiseStateChanged(nameof(CurrentTemperature), oldValue, temperature);
    }

    public override void UpdateTick()
    {
        if (IsHeating)
        {
            SetCurrentTemperature(Math.Min(TargetTemperature, CurrentTemperature + 0.4));
        }
    }
}
