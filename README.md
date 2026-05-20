# BetterWeather

BetterWeather is a Colony Survival mod that adds configurable weather states such as rain, storm, fog, and snow, including visual effects, world effects, persistence, commands, and optional audio hooks.

## Repository contents

- `BetterWeather.sln` - Visual Studio solution.
- `BetterWeather/BetterWeather.csproj` - .NET Framework 4.8 class library project.
- `BetterWeather/*.cs` - mod source files.

## Build

Requirements:

- Visual Studio or MSBuild with .NET Framework 4.8 targeting support.
- A local Colony Survival installation.

The project references Colony Survival and Unity assemblies through `ColonySurvivalManagedDir`. By default it points to the standard Steam install path:

## Runtime files

The mod can create local runtime files such as `weatherconfig.json`, `weatherstate.json`, and `weather.log`. These are ignored by Git so personal server state does not get committed accidentally.
