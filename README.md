# ATmega328P Digital Oscilloscope

A bare-metal digital oscilloscope based on the ATmega328P microcontroller, featuring hardware-timed ADC acquisition, UART-based binary data transfer and a cross-platform desktop waveform visualisation application.

The project combines low-level embedded firmware written in C with a C# desktop application built using .NET and Avalonia UI.

## Project Preview

![Oscilloscope screenshot 1](docs/Images/1.png)

### Application Screenshots

| Screenshot 2 | Screenshot 3 |
|---|---|
| ![Screenshot 2](docs/Images/2.png) | ![Screenshot 3](docs/Images/3.png) |

![Screenshot 4](docs/Images/4.png)

## Test Demonstrations

Recorded demonstrations of the oscilloscope application and acquisition workflow:

- [Watch Test 1 — Test1.webm](docs/videos/Test1.webm)
- [Watch Test 2 — Test2.webm](docs/videos/Test2.webm)

## 1. Download

Download the latest build from the project's [GitHub Releases](https://github.com/sahilsambherao1308/Atmega328p-digital-oscilloscope/releases/latest) page.

| Release asset | Description |
|---|---|
| `DesktopApp-windows-x64.exe` | Standalone Windows 64-bit application |
| `DesktopApp-linux-x64.tar.gz` | Linux 64-bit application package |
| `oscilloscope-atmega328p.hex` | Precompiled ATmega328P firmware |
| `SHA256SUMS.txt` | SHA-256 checksums |

For normal usage, download the desktop application for your operating system and the firmware HEX file.

## 2. Hardware Requirements

- Arduino Uno R3 with ATmega328P.
- USB cable for connecting the Arduino to the computer.
- Windows 64-bit or Linux 64-bit computer.

The firmware is configured for a 16 MHz ATmega328P.

---

## 3. Windows Setup

### Step 1 — Download the required files

From the [latest release](https://github.com/sahilsambherao1308/Atmega328p-digital-oscilloscope/releases/latest), download:

- `DesktopApp-windows-x64.exe`
- `oscilloscope-atmega328p.hex`

### Step 2 — Install AVRDUDE

AVRDUDE is used to flash the firmware onto the Arduino.

1. Visit the [official AVRDUDE releases](https://github.com/avrdudes/avrdude/releases).
2. Download the Windows 64-bit package.
3. Extract it and make the AVRDUDE executable available through your system PATH.

Verify the installation in PowerShell:

```powershell
avrdude --version
```

### Step 3 — Identify the Arduino COM port

1. Connect the Arduino Uno using USB.
2. Open Windows Device Manager.
3. Expand **Ports (COM & LPT)**.
4. Note the assigned port, for example `COM5`.

### Step 4 — Flash the firmware

Open PowerShell in the directory containing the HEX file.

Run:

```powershell
avrdude -c arduino -P COM5 -b 115200 -p atmega328p -D -U flash:w:oscilloscope-atmega328p.hex:i
```

Replace `COM5` with the actual COM port of your Arduino.

Wait for AVRDUDE to finish programming.

### Step 5 — Launch the application

Double-click:

```text
DesktopApp-windows-x64.exe
```

The published Windows application is self-contained and does not require a separate .NET runtime installation.

### Step 6 — Connect the oscilloscope

1. Open the application.
2. Click **Refresh Ports**.
3. Select the Arduino COM port.
4. Click **Connect**.
5. Configure the sample count and acquisition timebase.
6. Start a single capture or continuous acquisition.

---

## 4. Linux Setup (Ubuntu/Debian)

### Step 1 — Download the required files

From the [latest release](https://github.com/sahilsambherao1308/Atmega328p-digital-oscilloscope/releases/latest), download:

- `DesktopApp-linux-x64.tar.gz`
- `oscilloscope-atmega328p.hex`

### Step 2 — Install AVRDUDE

Open the terminal:

```bash
sudo apt update
sudo apt install avrdude
```

Verify:

```bash
avrdude --version
```

### Step 3 — Identify the Arduino serial port

Connect the Arduino through USB.

Run:

```bash
ls /dev/ttyACM* /dev/ttyUSB* 2>/dev/null
```

Common device names include:

```text
/dev/ttyACM0
/dev/ttyUSB0
```

Use the device name detected on your computer.

### Step 4 — Configure serial permissions

Add your Linux user to the `dialout` group:

```bash
sudo usermod -aG dialout "$USER"
```

Log out and log back in for the permissions to take effect.

### Step 5 — Flash the firmware

Open a terminal in the folder containing the HEX file.

For an Arduino detected as `/dev/ttyACM0`, run:

```bash
avrdude -c arduino -P /dev/ttyACM0 -b 115200 -p atmega328p -D -U flash:w:oscilloscope-atmega328p.hex:i
```

Replace `/dev/ttyACM0` with your actual serial device.

### Step 6 — Extract the desktop application

Navigate to the directory containing the downloaded Linux archive:

```bash
tar -xzf DesktopApp-linux-x64.tar.gz
```

Enter the extracted folder:

```bash
cd DesktopApp-linux-x64
```

Make the application executable:

```bash
chmod +x DesktopApp
```

### Step 7 — Launch the application

```bash
./DesktopApp
```

### Step 8 — Connect and acquire data

1. Click **Refresh Ports**.
2. Select the Arduino serial port.
3. Click **Connect**.
4. Configure acquisition settings.
5. Start capturing signals.

---

## 5. Using the Application

The desktop application provides:

- Serial port discovery and connection management.
- Single-shot acquisition.
- Continuous acquisition.
- Adjustable sample count and horizontal timebase.
- Adjustable vertical sensitivity (V/div).
- Vertical waveform positioning.
- Software AC-coupling display mode.
- Minimum, maximum, average and peak-to-peak measurements.
- Estimated signal frequency.
- Binary packet validation and CRC verification.
- Serial diagnostics and acquisition timing information.

The desktop application supports up to 500 samples per acquisition and a configured sampling-rate limit of 8,400 samples per second.

## 6. Communication Protocol

The desktop application communicates with the ATmega328P firmware using UART.

Supported commands:

```text
CAPTURE,<sample_count>,<scan_duration_us>
PACKET
```

The `CAPTURE` command initiates a new acquisition. Once the acquisition is complete, the desktop sends `PACKET` to request the captured data.

### Binary Packet Structure

| Field | Size |
|---|---:|
| Synchronisation bytes (`A5 5A`) | 2 bytes |
| Protocol version | 1 byte |
| Packet type | 1 byte |
| Sequence number | 2 bytes |
| Sample count | 2 bytes |
| Actual sample interval | 4 bytes |
| ADC reference voltage | 2 bytes |
| ADC sample data | 2 × N bytes |
| CRC-16 | 2 bytes |

Multi-byte values use little-endian byte ordering.

The firmware uses CRC-16/CCITT-FALSE for packet integrity verification. The desktop parser validates the received packet before accepting the captured waveform.

---

## 7. Build From Source

For developers who want to compile the firmware and desktop application independently.

### Requirements

**Firmware**
- AVR-GCC
- AVR-libc
- GNU Make
- AVR binutils

**Desktop**
- .NET 10 SDK

### Clone the Repository

```bash
git clone https://github.com/sahilsambherao1308/Atmega328p-digital-oscilloscope.git
```

Enter the project directory:

```bash
cd Atmega328p-digital-oscilloscope
```

### Install Firmware Build Dependencies (Ubuntu)

```bash
sudo apt update
sudo apt install build-essential gcc-avr avr-libc binutils-avr avrdude
```

### Build Firmware

```bash
make -C firmware
```

The generated ELF and HEX files will appear inside the `firmware/` directory.

### Build the Desktop Application

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

Restore dependencies:

```bash
dotnet restore desktop/DesktopApp.csproj
```

Build:

```bash
dotnet build desktop/DesktopApp.csproj -c Release
```

Run:

```bash
dotnet run --project desktop/DesktopApp.csproj -c Release
```

---

## 8. Project Structure

The repository is organised into three main directories: `firmware`, `desktop` and `docs`.

### Repository Structure Diagram

```mermaid
flowchart TB
    ROOT["Atmega328p-digital-oscilloscope"]

    ROOT --> FW["firmware/"]
    ROOT --> DESK["desktop/"]
    ROOT --> DOCS["docs/"]

    FW --> FS["src/"]
    FW --> MAKE["Makefile"]
    FW --> HEX["oscilloscope.hex"]

    FS --> F1["acquisition · ADC · buffer"]
    FS --> F2["command · packet · timer"]
    FS --> F3["main · UART · configuration"]

    DESK --> SERVICES["Services/"]
    DESK --> MODELS["Models/"]
    DESK --> VM["ViewModels/"]
    DESK --> VIEWS["Views/"]

    DOCS --> MANUAL["Design-Manual.pdf"]
    DOCS --> IMG["Images/"]
    DOCS --> VID["videos/"]

    IMG --> I1["1.png · 2.png · 3.png · 4.png"]
    VID --> V1["Test1.webm · Test2.webm"]
```

### Directory Layout

```text
Atmega328p-digital-oscilloscope/
│
├── desktop/
│   ├── Assets/
│   ├── Models/
│   ├── Services/
│   ├── ViewModels/
│   ├── Views/
│   ├── App.axaml
│   ├── App.axaml.cs
│   ├── DesktopApp.csproj
│   ├── Program.cs
│   └── ViewLocator.cs
│
├── firmware/
│   ├── src/
│   │   ├── acquisition.c / .h
│   │   ├── adc.c / .h
│   │   ├── buffer.c / .h
│   │   ├── command.c / .h
│   │   ├── main.c
│   │   ├── packet.c / .h
│   │   ├── project_config.h
│   │   ├── timer.c / .h
│   │   └── uart.c / .h
│   ├── Makefile
│   └── oscilloscope.hex
│
├── docs/
│   ├── Images/
│   │   ├── 1.png
│   │   ├── 2.png
│   │   ├── 3.png
│   │   └── 4.png
│   ├── videos/
│   │   ├── Test1.webm
│   │   └── Test2.webm
│   └── Design-Manual.pdf
│
├── .gitignore
└── README.md
```

---

## 9. Documentation and References

### Engineering Design Manual

For detailed information about the system architecture, firmware design, peripheral configuration and implementation decisions:

**[Open the Engineering Design Manual (PDF)](docs/Design-Manual.pdf)**

### ATmega328P Datasheet

Official Microchip documentation:

[ATmega328P Datasheet — Microchip](https://ww1.microchip.com/downloads/en/DeviceDoc/Atmel-7810-Automotive-Microcontrollers-ATmega328P_Datasheet.pdf)

---

## Support the Project

If you find this project interesting or useful, consider giving the repository a ⭐ on GitHub.

Feedback, suggestions and contributions are always welcome. Feel free to open an issue or contribute to improving the project.

Thank you for checking out this project!
