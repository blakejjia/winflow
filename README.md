<p align="center">
  <img src="docs/assets/app-logo.png" width="80" height="80" alt="WinFlow Logo" />
</p>

<h1 align="center">WinFlow</h1>

<p align="center">
  <strong>Native, Privacy-First Speech-to-Text Dictation, In-Place AI Text Transformation & Meeting Intelligence for Windows.</strong>
</p>

<p align="center">
  <a href="https://github.com/blakejjia/winflow/releases/latest"><img src="https://img.shields.io/github/v/release/blakejjia/winflow?style=flat-square&color=0078D4" alt="Release" /></a>
  <a href="https://github.com/blakejjia/winflow/actions"><img src="https://img.shields.io/github/actions/workflow/status/blakejjia/winflow/ci.yml?branch=main&style=flat-square&label=Build" alt="CI Status" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D4?style=flat-square&logo=windows" alt="Platform" />
  <img src="https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Architecture-x64-blue?style=flat-square" alt="Arch x64" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-green?style=flat-square" alt="License" /></a>
</p>

<p align="center">
  <a href="#-downloads">Downloads</a> •
  <a href="#-visual-showcase">Showcase</a> •
  <a href="#-key-features">Features</a> •
  <a href="#%EF%B8%8F-keyboard-shortcuts">Shortcuts</a> •
  <a href="#-getting-started">Getting Started</a> •
  <a href="#%EF%B8%8F-tech-stack">Tech Stack</a>
</p>

---

WinFlow is a native Windows desktop utility designed for lightning-fast speech-to-text dictation, in-place AI text editing, and intelligent meeting transcription. Powered by low-level Windows APIs (**WASAPI loopback audio**, **native non-activating layered HUD**, **Windows DPAPI**), WinFlow seamlessly fits into any workflow without taking window focus or interrupting your focus.

Bring your own API key (Groq, OpenAI, Ollama, or any OpenAI-compatible endpoint) and enjoy ultra-fast, privacy-first voice writing without monthly subscription lock-ins.

---

## 📸 Visual Showcase

<div align="center">

### 🎙️ The Voice-Writing Space
*Personal dashboard with today's dictations, WPM speed, streak tracker, and audio device control.*

<img src="docs/assets/winflow-interface.png" width="90%" alt="WinFlow Main Dashboard" style="border-radius: 8px; box-shadow: 0 4px 16px rgba(0,0,0,0.15);" />

<br/><br/>

### 📋 Wispr-Flow Style Meeting Intelligence
*Simultaneous dual-loop recording (Mic + System Audio), auto map-reduce summarization, and grounded Q&A.*

| 📝 Themed Markdown Minutes | 💬 Diarized Conversation | 🤖 Grounded Meeting Q&A |
| :---: | :---: | :---: |
| <img src="docs/assets/notes-summary.png" width="310" alt="Meeting Summary" /> | <img src="docs/assets/notes-transcript.png" width="310" alt="Diarized Transcript" /> | <img src="docs/assets/notes-ask.png" width="310" alt="Ask AI Chat" /> |
| *Auto-structured minutes, action items & reading time* | *Dual-speaker bubbles (`[You]` vs `[Others]`)* | *Streaming Q&A strictly grounded in the meeting* |

<br/>

### 🗂️ Chronological Meeting Library
*Date-grouped meeting timeline (Today, Yesterday, Date headers) with real-time keyword search.*

<img src="docs/assets/notes-search.png" width="85%" alt="Notes Search & Library" style="border-radius: 8px; box-shadow: 0 4px 16px rgba(0,0,0,0.15);" />

</div>

---

## ✨ Key Features

### 🎙️ Push-to-Talk & Smart Lock Modes
- **Push-to-Talk**: Hold <kbd>CapsLock</kbd> to record, release to transcribe and paste directly into the active application.
- **Hands-Free Lock Mode**: Double-tap <kbd>CapsLock</kbd> to lock recording for long dictations.
- **Non-Activating Floating Overlay HUD**: A sleek, minimal waveform bar floats on screen while recording, providing real-time audio visualization without ever stealing keyboard or window focus.
- **Accidental-Tap Guard & Game Passthrough**: Normal taps pass through cleanly; automatically suspends hotkeys when fullscreen games or elevated admin windows are active.

### 🧠 In-Place AI Text Transformation
- **Context-Aware Editing**: With screen context enabled, detects selected text in your foreground window (VS Code, Word, Chrome, Notion, Slack).
- **Spoken Instructions**: Speak commands like *"translate to French"*, *"format as JSON"*, or *"make this concise"* to rewrite highlighted text directly in place.
- **Active Window Context**: With your permission, WinFlow uses the active window screenshot, title and process name to ground transcription spelling and syntax.

### 📋 Intelligent Meeting Notes
- **Dual-Channel Loopback Audio**: Captures your local microphone and system audio (e.g. Zoom, Teams, Google Meet, YouTube) simultaneously.
- **Map-Reduce Long Summaries**: Multi-hour meetings are automatically condensed section by section without hitting prompt token limits.
- **Ask Note AI**: Interactive chat box right inside the note page. Ask questions with streaming responses grounded strictly in the meeting transcript and minutes.
- **Private "My Thoughts"**: Dedicated local scratchpad with debounced auto-saving—strictly private and never sent to cloud models or exported.

### ⚡ Instant Offline Snippets & Custom Vocabulary
- **Zero-Latency Snippet Expander**: Speak trigger phrases to instantly expand templates (e.g., *"my email"* → `you@example.com`) without network or AI latency.
- **Personal Words Dictionary**: Teach WinFlow your specific technical jargon, acronyms, and proper names for 100% spelling precision.

### App writing and local usage

Open **Settings → App writing**. Usage recording, long-term reports and writing preferences start off. They work independently of screen context.

- **Adapt writing to each app** matches the process at the start of dictation. Configure comma-separated names for Chat, Email, Code, Document, Prompt and Notes. Names match exactly, ignoring case and an optional `.exe` suffix. The preview checks unsaved rules. After dictating, the panel shows the last eligible process name in memory to help configure new apps.
- Normal cleanup sends a fixed style preference. This feature does not send process names, titles, screenshots or URLs. Screen context is a separate permission. Browsers have one rule for all tabs. Snippets and selection edits bypass writing preferences.
- **Save app usage in History** adds an optional local usage record to each eligible dictation. Only configured names are saved. Other processes are grouped under **Other**. Privacy exclusions suppress both features. Audio and ordinary transcript processing still follow your provider settings.
- The summary counts initial attempts in retained history, including failures. A manual recovery does not add a second attempt. History holds at most 200 items, subject to the retention period in Privacy. Clearing dictation data removes the associated usage records. Switching off logging stops new records.
- Usage includes style or mode, initial outcome, successful word count, transcription and cleanup durations, and the cleanup model and token counts when returned. Missing token counts are unknown. These figures exclude vision calls, meeting notes, and manual retries and cannot establish total billing.

### Insights and weekly reports

1. Turn on **Settings → App writing → Save app usage in History**. Open **Insights** for a rolling seven-day report. Use the arrows for earlier periods and **Copy report** to copy a text summary, including app and model names.
2. To keep totals after transcript removal, opt in to **Keep daily reports for 365 days**. The archive starts with available usage records. It stores daily aggregates in the local history file, separate from transcript entries. Switching it off deletes archived totals after confirmation. Clearing dictation data removes both. Without the archive, reports use up to 200 retained entries from the past year.
3. For cost estimates, enter USD per audio hour and per million cleanup input and output tokens in **App writing**. The current rates apply across all dates and cloud models. Leave unknown prices blank. Estimates exclude local inference costs, records of unknown origin, meetings, vision, manual retries and provider billing minimums. They are not invoices.

### Local inference and language

- In **Settings → AI & models**, enable **Use local models**. Start your own OpenAI-compatible services and enter the two base URLs and model IDs. The speech server must accept multipart WAV uploads at `/audio/transcriptions`. The chat server must support `/chat/completions`. The two base URLs can be identical. Only localhost, 127.0.0.1 and [::1] are accepted in this mode. Local requests omit bearer credentials. Leave the local vision model blank to disable screen context.
- **Check local models** checks model listings only. A provider can process requests even if it does not expose a catalog. WinFlow does not install model weights or control whether a local server forwards requests.
- **Settings → General → Interface language** switches the main interface between English and Simplified Chinese independently of speech recognition. Some tray messages, diagnostics and provider responses remain in English.

### 🛡️ Privacy & Local Security First
- **Hardware-Backed Encryption**: Sensitive API keys are protected using **Windows DPAPI** (Data Protection API).
- **Safe Clipboard Handling**: When enabled, restores supported formats after pasting unless the clipboard has changed.
- **Zero Telemetry**: Notes and history are saved locally. Configured providers process audio and text under their retention policies. Screen context is opt-in under Settings → Privacy and may send screenshots, app names, titles and selections.

---

## ⌨️ Keyboard Shortcuts

| Shortcut | Interaction | Behavior |
| :--- | :--- | :--- |
| **Hold <kbd>CapsLock</kbd>** | Push-to-Talk | Records while held down; transcribes and pastes upon release |
| **Double-tap <kbd>CapsLock</kbd>** | Hands-Free Lock | Starts continuous hands-free recording session |
| **Tap <kbd>CapsLock</kbd>** | Stop & Paste | Stops active hands-free recording and pastes transcription |
| **<kbd>Shift</kbd> + <kbd>CapsLock</kbd>** | Native Toggle | Standard Windows CapsLock capitalization toggle |
| **<kbd>Escape</kbd>** | Cancel | Aborts current recording without transcribing or pasting |

---

## 📦 Downloads

Choose the package that suits your preference from the **[Latest Release (v1.0.0)](https://github.com/blakejjia/winflow/releases/latest)**:

| Distribution | File | Description |
| :--- | :--- | :--- |
| **Setup Wizard** *(Recommended)* | `WinFlow-1.0.0-Setup.exe` | Standard Windows installer with desktop/start menu shortcuts, per-user setup, and clean uninstaller |
| **Portable Single-File** | `WinFlow-v1.0.0-Portable.exe` | Fully self-contained single executable. Zero dependencies, run anywhere |
| **Portable Zip** | `WinFlow-v1.0.0-Portable.zip` | Standalone executable bundled with README and documentation |
| **Checksums** | `SHA256SUMS.txt` | Cryptographic verification hashes for all release artifacts |

---

## 🚀 Getting Started

### Prerequisites
- **OS**: Windows 10 (1809+) or Windows 11 (x64)
- **.NET Runtime**: Pre-packaged in the self-contained releases. (For building from source, install [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)).
- Cloud inference needs a compatible provider and API key. Local inference needs running speech and chat servers as described above.

### Configuration
1. Launch WinFlow (it will appear in your Windows System Tray).
2. Open **Settings → AI & models**.
3. Enter your API Key and preferred models:
   - **Transcription Model**: `whisper-large-v3-turbo` (or `whisper-large-v3`)
   - **Post-Processing Model**: `llama-3.3-70b-versatile` or `openai/gpt-oss-20b`
4. Press <kbd>Save</kbd>. Settings apply immediately without restarting!

---

## 🛠️ Building from Source

```powershell
# 1. Clone the repository
git clone https://github.com/blakejjia/winflow.git
cd winflow

# 2. Build and launch detached
./run.ps1

# 3. Run unit tests
dotnet test tests/WinFlow.Tests/WinFlow.Tests.csproj

# 4. Publish self-contained executable locally
./scripts/publish.ps1
```

---

## 🏗️ Tech Stack & Architecture

- **UI Framework**: WPF on modern .NET 10 with [WPF-UI](https://github.com/lepoco/wpfui) (Windows 11 Fluent Design & Mica/Acrylic styling)
- **Audio Engine**: WASAPI (Windows Audio Session API) via NAudio for low-latency microphone and system loopback capture
- **Overlay Window**: Pure Win32 layered window (`UpdateLayeredWindow` + GDI/DIB section) for transparent, hardware-accelerated floating HUD with zero window activation/focus-stealing
- **Markdown Rendering**: [Markdig](https://github.com/xoofx/markdig) + [Neo.Markdig.Xaml](https://github.com/neocan/Neo.Markdig.Xaml) mapped into native WPF `FlowDocument`
- **Installer**: [Inno Setup 6](https://jrsoftware.org/isinfo.php) with non-elevated per-user installation support

---

## 📄 License

This project is open-source software licensed under the **[MIT License](LICENSE)**.
