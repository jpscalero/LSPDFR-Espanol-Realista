using System;
using EcoCore.API.Events;

namespace EcoCore.API
{
    /// <summary>Safe output helpers: console/notification failures never escape into resources.</summary>
    public static class EcoOutput
    {
        public static void Print(string message)
        {
            try
            {
                ILspdfrGame game = LspdfrBridge.Game;
                if (game != null) game.PrintToConsole(message ?? string.Empty);
            }
            catch { }
        }

        public static void Notify(string text)
        {
            try
            {
                ILspdfrGame game = LspdfrBridge.Game;
                if (game != null) game.ShowNotification(text ?? string.Empty);
            }
            catch { }
        }

        public static void PublishNotification(IEcoEventBus bus, string title, string message, NotificationLevel level)
        {
            if (bus == null) return;
            try { bus.Publish(new NotificationEvent(title ?? string.Empty, message ?? string.Empty, level)); }
            catch { }
        }
    }
}
