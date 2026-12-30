# MedievalChess

Desktopowa gra w szachy (C# / WPF / .NET 10.0) w średniowiecznej oprawie graficznej, działająca w trybie pełnego ekranu.

## Wymagania po sklonowaniu
1. .NET 10.0 SDK (Windows).
2. Pobierz silnik Stockfish (wariant Windows x64) ze strony `https://stockfishchess.org/download/`, rozpakuj plik `.exe`, zmień jego nazwę na `stockfish.exe` i umieść w:
   `MedievalChess/Assets/Engines/stockfish.exe`
3. Otwórz rozwiązanie w Visual Studio i uruchom projekt (`Debug` / `Any CPU` — projekt wymusza `PlatformTarget=x64`).