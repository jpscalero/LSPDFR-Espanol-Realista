using System;

namespace EcoCore.API
{
    public enum PlayerWindowAction { None = 0, RollDown = 1, RollUp = 2 }
    public enum PlayerWindowCommand { None = 0, Down = 1, Up = 2, Toggle = 3, Status = 4 }

    /// <summary>Lightweight driver-window settings stored in [Player] of ecocore.ini.</summary>
    public sealed class PlayerWindowSettings
    {
        public bool Enabled = true;
        public int RollUpDelayMs = 1000;

        public static PlayerWindowSettings FromGlobal(IEcoGlobalConfig config)
        {
            PlayerWindowSettings settings = new PlayerWindowSettings();
            if (config == null) return settings;
            settings.Enabled = config.GetBool("Player", "RollDownWindowOnAim", true);
            settings.RollUpDelayMs = config.GetInt("Player", "RollUpWindowDelayMs", 1000, 0, 5000);
            return settings;
        }
    }

    /// <summary>
    /// Pure window state machine. Rolls the driver window down once when aiming from inside a
    /// vehicle and rolls it up after the configured delay once the player stops aiming. It never
    /// touches acceleration, brakes, steering, weight, seatbelt or engine state.
    /// </summary>
    public sealed class PlayerWindowPolicy
    {
        private readonly PlayerWindowSettings _settings;
        private bool _wasAiming;
        private bool _windowDown;
        private bool _heldByUser;
        private DateTime _rollUpAtUtc = DateTime.MaxValue;

        public PlayerWindowPolicy(PlayerWindowSettings settings)
        {
            _settings = settings ?? new PlayerWindowSettings();
        }

        public bool IsWindowDown { get { return _windowDown; } }

        public PlayerWindowAction Update(bool inVehicle, bool aiming, DateTime utcNow)
        {
            if (!_settings.Enabled) return PlayerWindowAction.None;
            if (!inVehicle)
            {
                _wasAiming = false;
                _windowDown = false;
                _heldByUser = false;
                _rollUpAtUtc = DateTime.MaxValue;
                return PlayerWindowAction.None;
            }
            if (aiming)
            {
                _rollUpAtUtc = DateTime.MaxValue;
                if (!_wasAiming && !_windowDown)
                {
                    _wasAiming = true;
                    _windowDown = true;
                    _heldByUser = false;
                    return PlayerWindowAction.RollDown;
                }
                _wasAiming = true;
                return PlayerWindowAction.None;
            }
            _wasAiming = false;
            if (!_windowDown || _heldByUser) return PlayerWindowAction.None;
            if (_rollUpAtUtc == DateTime.MaxValue)
            {
                _rollUpAtUtc = utcNow.AddMilliseconds(_settings.RollUpDelayMs);
                if (_settings.RollUpDelayMs > 0) return PlayerWindowAction.None;
            }
            if (utcNow >= _rollUpAtUtc)
            {
                _windowDown = false;
                _rollUpAtUtc = DateTime.MaxValue;
                return PlayerWindowAction.RollUp;
            }
            return PlayerWindowAction.None;
        }

        public PlayerWindowAction ManualDown()
        {
            _windowDown = true;
            _heldByUser = true;
            _rollUpAtUtc = DateTime.MaxValue;
            return PlayerWindowAction.RollDown;
        }

        public PlayerWindowAction ManualUp()
        {
            _windowDown = false;
            _heldByUser = false;
            _rollUpAtUtc = DateTime.MaxValue;
            return PlayerWindowAction.RollUp;
        }

        public PlayerWindowAction ManualToggle()
        {
            return _windowDown ? ManualUp() : ManualDown();
        }

        public void Reset()
        {
            _wasAiming = false;
            _windowDown = false;
            _heldByUser = false;
            _rollUpAtUtc = DateTime.MaxValue;
        }

        /// <summary>Parses the argument of "eco windows [down|up|toggle|status]". Empty means toggle.</summary>
        public static PlayerWindowCommand ParseCommand(string argument)
        {
            string value = (argument ?? string.Empty).Trim().ToLowerInvariant();
            if (value.Length == 0) return PlayerWindowCommand.Toggle;
            switch (value)
            {
                case "down": case "bajar": return PlayerWindowCommand.Down;
                case "up": case "subir": return PlayerWindowCommand.Up;
                case "toggle": case "alternar": return PlayerWindowCommand.Toggle;
                case "status": case "estado": return PlayerWindowCommand.Status;
                default: return PlayerWindowCommand.None;
            }
        }
    }
}
