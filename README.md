# Taxi Stand Crowd Fix

A code mod for Cities: Skylines II. It stops citizens from crowding and circling around taxi stands.

Paradox Mods: https://mods.paradoxplaza.com/mods/175323/Windows

## How it works

The game lists taxi stands as places for a short leisure stop, sends passers-by there, and they end up searching for a route over and over. The mod removes stands from that list (`ConnectedActivityLocation`) and lets citizens already on their way go on to their real destination. Citizens who want a taxi are not affected.

## Building

Requires the Cities: Skylines II modding toolchain.

```
dotnet build TaxiStandFix.csproj -c Release -p:Quiet=true
```

Without `-p:Quiet=true` the build also writes a log with frame rate and detour counts.

## Feedback

Please open an issue on this repository.

---

《城市：天际线 II》模组，解决行人在出租车招呼站打转、挤成一团的问题。问题反馈请在本仓库提交 Issue。

《城市：天際線 II》模組，解決行人在計程車招呼站打轉、擠成一團的問題。問題回報請在本儲存庫開 Issue。
