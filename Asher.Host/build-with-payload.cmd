@echo off
setlocal
set CONFIG=%1
if "%CONFIG%"=="" set CONFIG=Debug

echo Building Asher install payload dependencies (%CONFIG% x86)...

dotnet build "%~dp0..\Asher.SDK\Asher.SDK.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.DebugEnabler\Asher.Patching.DebugEnabler.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.IntroSkipper\Asher.Patching.IntroSkipper.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.GraphicsDeprofiler\Asher.Patching.GraphicsDeprofiler.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.MuteVoiceActing\Asher.Patching.MuteVoiceActing.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.OverheatDisabler\Asher.Patching.OverheatDisabler.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.PrevStateFix\Asher.Patching.PrevStateFix.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.SwitchLang\Asher.Patching.SwitchLang.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.FullscreenSwitch\Asher.Patching.FullscreenSwitch.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.RichPresence\Asher.Patching.RichPresence.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.DisableAirSeek\Asher.Patching.DisableAirSeek.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Patching.DisableDropDespawn\Asher.Patching.DisableDropDespawn.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Runtime\Asher.Runtime.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0..\Asher.Launcher\Asher.Launcher.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

dotnet build "%~dp0Asher.Host.csproj" -c %CONFIG% -p:Platform=x86
if errorlevel 1 exit /b 1

echo Asher.Host build complete with install-payload.
endlocal
