# Plugins

`Core/` obsahuje simulační jádro (`CivDle.Core.dll` pro .NET Standard 2.1)
a jeho závislosti (System.Text.Json a spol.). Složka je **generovaná** a není
v gitu — vyrábí ji `tools/build/sync-unity-plugins.ps1` (volá ho i
`open-unity.cmd` a `build.ps1`).

Spike F0 (4. 10. 2026) ověřil, že Unity 6000.5 (Mono) bere všechny závislosti
System.Text.Json bez konfliktu — žádnou není potřeba vynechávat.
