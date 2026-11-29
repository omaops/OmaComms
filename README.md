\# OmaComms



\*\*OmaComms\*\* is a non-intrusive, push-to-talk (PTT) desktop AI voice and screen assistant for Windows. By pressing a single hotkey or mouse button, OmaComms captures your active display and voice question, sends them to Google Gemini, and speaks the answer back through your chosen headset or speakers using offline neural text-to-speech.



It supports both \*\*General AI Mode\*\* (for everyday desktop help, productivity, troubleshooting, and second-screen Q\&A) and \*\*Game Mode\*\* (with tailored profiles for tactical shooters, extraction games, sims, MOBAs, and more).



\---



\## Key Features



\* \*\*Non-Intrusive by Design:\*\* Runs quietly in a separate window or minimized to your Windows System Tray. It does \*\*not\*\* inject into game processes, modify game files, read game memory, or overlay hooks onto DirectX/Vulkan.

\* \*\*Push-to-Talk Voice \& Vision:\*\* Press your bound key once to capture a screenshot of your selected monitor and open your mic; press it again to transmit and hear the spoken response.

\* \*\*Dual Operating Modes:\*\* Switch anytime between \*\*General AI\*\* and \*\*Game Mode\*\* (with 25+ supported game profiles and quick-reference maps).

\* \*\*Offline Neural Voices (Piper TTS):\*\* Ships with \*\*2 pre-installed Piper voices\*\* for fast, natural offline speech—and lets you drop in any additional Piper voice model you want.

\* \*\*Privacy-First Local Storage:\*\* All settings and your API key remain on your local machine.



\---



\## Getting a Free Gemini API Key



OmaComms requires a Google Gemini API key to process voice and screen queries. Google offers a \*\*free tier\*\* through Google AI Studio using any standard Google account.



1\. Go to \*\*\[Google AI Studio](https://aistudio.google.com/)\*\* and sign in with your Google account.

2\. In the left sidebar (or top menu), click \*\*Get API key\*\*.

3\. Click \*\*Create API key\*\*, select or create a Google Cloud project if prompted, and copy the generated key.

4\. Open \*\*OmaComms\*\*, click \*\*Configure Key\*\* (on the Setup screen) or \*\*API Key\*\* (in the main toolbar), paste your key, and click \*\*Save Key\*\*.



> \*\*Alternative:\*\* You can also set a Windows environment variable named `GEMINI\_API\_KEY` with your key, and OmaComms will detect it automatically.



\---



\## How to Use OmaComms



\### 1. Initial Setup

When you launch OmaComms, configure your devices on the \*\*Session Setup\*\* screen:

\* \*\*Capture Display:\*\* Choose the monitor OmaComms will screenshot when you press Push-to-Talk (ideal if you play on Monitor 1 and keep OmaComms on Monitor 2).

\* \*\*Microphone Input:\*\* Select the microphone you speak into.

\* \*\*Speaker / Headset Output:\*\* Select where you want spoken replies to play.

\* \*\*Installed Piper Voice Model:\*\* Pick one of the included voices (or any custom voice you added).

\* \*\*Push-to-Talk Binding:\*\* Pick a preset from the dropdown or click \*\*Capture\*\* and press any keyboard key or extra mouse button (such as `MMB`, `Mouse 4`, or `Mouse 5`).

\* \*\*Gemini API Authentication:\*\* Click \*\*Configure Key\*\* and save your free Google AI Studio key.



Click \*\*Start Session →\*\* to enter the main comms window.



\### 2. During a Session

1\. \*\*Press your PTT key once\*\* — You will hear a subtle radio click, the top banner will turn red (`LISTENING`), and OmaComms will capture your selected screen and record your voice.

2\. \*\*Ask your question\*\* — Speak naturally (e.g., \*"What am I looking at here?"\*, \*"Check my ammo and timer"\*, or \*"Summarize the error on my screen"\*).

3\. \*\*Press your PTT key again\*\* — OmaComms sends the frame and audio to Gemini, displays the transcript in the window, and speaks the reply aloud.

4\. \*\*Toolbar Controls:\*\*

&#x20;  \* \*\*Mode: Game / General AI:\*\* Toggle between general desktop assistance and game-specific callouts.

&#x20;  \* \*\*Game Dropdown:\*\* Switch between supported game profiles on the fly.

&#x20;  \* \*\*New Session:\*\* Clears the current conversation history and starts fresh.

&#x20;  \* \*\*Voice Model:\*\* Switch between installed Piper voices without restarting.

&#x20;  \* \*\*Vol Slider:\*\* Adjusts spoken response and radio-click volume.

&#x20;  \* \*\*To Tray:\*\* Minimizes OmaComms cleanly to the Windows System Tray.



\---



\## Adding Reference Maps



OmaComms includes a built-in \*\*Reference Maps\*\* quick-viewer. Currently, reference maps are supported for \*\*Arena Breakout: Infinite\*\*, with support for additional games planned in future updates.



1\. Open the `maps` folder located in the same directory as `OmaComms.exe` (OmaComms creates this folder automatically on first launch).

2\. Place your map images (`.jpg`, `.jpeg`, or `.png`) inside the `maps` folder using the exact filenames below:



| Map Button | Accepted Filenames |

| :--- | :--- |

| \*\*Farm\*\* | `farm.jpg`, `farm.jpeg`, `farm.png` |

| \*\*Valley\*\* | `valley.jpg`, `valley.jpeg`, `valley.png` |

| \*\*Armory\*\* | `armory.jpg`, `armory.jpeg`, `armory.png` |

| \*\*Airport\*\* | `airport.jpg`, `airport.jpeg`, `airport.png` |

| \*\*TV Station\*\* | `tv\_station.jpg`, `tv station.jpg`, `tvstation.jpg`, `tv\_station.png` |

| \*\*Northridge\*\* | `northridge.jpg`, `northridge.jpeg`, `northridge.png` |

| \*\*Bay\*\* | `bay.jpg`, `bay.jpeg`, `bay.png` |

| \*\*Lab 76\*\* | `lab\_76.jpg`, `lab 76.jpg`, `lab76.jpg`, `lab\_76.png` |



3\. When \*\*Mode: Game\*\* is active and \*\*Arena Breakout: Infinite\*\* is selected, click any map button to open it in a zoomable viewer on your secondary screen.



\---



\## Voice Models \& Piper TTS



OmaComms uses \*\*\[Piper](https://github.com/rhasspy/piper)\*\* for fast, local text-to-speech synthesis.

\* \*\*Ready Out of the Box:\*\* OmaComms ships with \*\*2 pre-installed Piper voices\*\*, so you do not need to download anything to get started.

\* \*\*Automatic Fallback:\*\* If no Piper `.onnx` voice models are found, OmaComms automatically falls back to Windows built-in System Speech (SAPI) so audio output still works.

\* \*\*First-Run Engine Check:\*\* If the Piper runtime files are ever missing from the app directory, OmaComms will automatically download and extract the official Windows Piper release with a progress bar.



\### How to Download and Add More Piper Voices

You can add any voice from the official Piper voice repository on Hugging Face:



1\. Visit \*\*\[rhasspy/piper-voices on Hugging Face](https://huggingface.co/rhasspy/piper-voices/tree/main)\*\*.

2\. Browse by language and region (for example: `en` → `en\_US` or `en\_GB` → choose a speaker such as `amy`, `ryan`, `lessac`, or `alan` → choose a quality folder such as `medium` or `high`).

3\. Download \*\*both\*\* required files for that voice (they must have matching names):

&#x20;  \* The model file: `<voice-name>.onnx` \*(e.g., `en\_US-ryan-medium.onnx`)\*

&#x20;  \* The config file: `<voice-name>.onnx.json` \*(e.g., `en\_US-ryan-medium.onnx.json`)\*

4\. Place both the `.onnx` and `.onnx.json` files inside the `piper` folder (or any subfolder inside your `OmaComms` installation directory).

5\. Restart OmaComms (or click \*\*Voice Model\*\* in the main window) to select your newly added voice.



\---



\## Privacy \& Data Handling



\* \*\*No Telemetry or Developer Servers:\*\* OmaComms does not collect analytics, usage logs, or personal data, and does \*\*not\*\* transmit anything to the developer.

\* \*\*Direct to Gemini Only:\*\* Your captured screenshot and push-to-talk audio are sent \*\*only\*\* from your PC directly to Google's Gemini API using your own API key.

\* \*\*Local Storage:\*\* Your preferences and API key are stored locally in `settings.json` inside the OmaComms application folder. Delete `settings.json` at any time to wipe your saved key and reset preferences.



\---



\## Disclaimer \& Fair Use Notice



OmaComms is intended as a \*\*general-purpose desktop and second-screen AI assistant\*\*. While it is completely non-intrusive (it performs standard screen capture and audio recording without hooking, injecting, or modifying any application), online multiplayer games maintain their own Terms of Service and anti-cheat policies regarding third-party tools and AI assistants.



\*\*Use OmaComms in online games strictly at your own discretion and risk.\*\* The developer is not responsible for any account warnings, suspensions, or bans resulting from how you choose to use this software.



\---



\## Support \& Credits



\* \*\*Developed by:\*\* Tinbite Solomon / OmaOps (\[github.com/omaops](https://github.com/omaops))

\* \*\*Voice Engine:\*\* \[Piper TTS](https://github.com/rhasspy/piper) by Rhasspy (MIT License)

\* \*\*Support Development:\*\* OmaComms is provided completely free of charge. If you find it useful, consider supporting future updates via the donation link on the GitHub repository page.

