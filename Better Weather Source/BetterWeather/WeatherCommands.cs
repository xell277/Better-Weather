using System.Collections.Generic;
using Chatting;

namespace BetterWeather
{
    [ChatCommandAutoLoader]
    public sealed class WeatherCommands : IChatCommand
    {
        public bool TryDoCommand(Players.Player player, string chatItem, List<string> splits)
        {
            if (splits == null || splits.Count < 1)
            {
                return false;
            }

            string command = splits[0].ToLowerInvariant();
            if (command != "/weather" && command != "/bwweather")
            {
                return false;
            }

            if (splits.Count == 1)
            {
                Send(player, "Use /weather status|clear|rain|storm|fog|snow|random|on|off");
                return true;
            }

            string action = splits[1].ToLowerInvariant();
            switch (action)
            {
                case "status":
                    Send(player, WeatherModEntry.GetStatusText(player));
                    return true;
                case "clear":
                    WeatherModEntry.ForceWeather(WeatherKind.Clear);
                    Send(player, "Weather forced to Clear.");
                    return true;
                case "rain":
                    WeatherModEntry.ForceWeather(WeatherKind.Rain);
                    Send(player, "Weather forced to Rain.");
                    return true;
                case "storm":
                    WeatherModEntry.ForceWeather(WeatherKind.Storm);
                    Send(player, "Weather forced to Storm.");
                    return true;
                case "fog":
                    WeatherModEntry.ForceWeather(WeatherKind.Fog);
                    Send(player, "Weather forced to Fog.");
                    return true;
                case "snow":
                    if (player != null && !WeatherModEntry.IsPlayerInSnowZone(player))
                    {
                        Send(player, "Snow test blocked: you are not in a valid snow zone yet (mountain + minimum height).");
                        return true;
                    }

                    WeatherModEntry.ForceWeather(WeatherKind.Snow);
                    Send(player, "Weather forced to Snow.");
                    return true;
                case "random":
                    WeatherModEntry.RandomizeWeather();
                    Send(player, "Rolled a new random weather immediately.");
                    return true;
                case "on":
                    WeatherModEntry.SetEnabled(true);
                    Send(player, "BetterWeather enabled.");
                    return true;
                case "off":
                    WeatherModEntry.SetEnabled(false);
                    Send(player, "BetterWeather disabled and reset to Clear.");
                    return true;
                default:
                    Send(player, "Unknown option. Use /weather status|clear|rain|storm|fog|snow|random|on|off");
                    return true;
            }
        }

        private static void Send(Players.Player player, string message)
        {
            if (player != null)
            {
                Chat.Send(player, message);
            }
        }
    }
}
