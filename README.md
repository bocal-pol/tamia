# Tamia

A small desktop buddy for Windows. A chipmunk (or a potato, a fox, a Viking and more) sits in a corner of your screen or in the taskbar. It shows your music and your next calendar event, and it talks.

Tamia is one file of C#. It has no installer and no dependency to download.

## Features

- **Music.** Shows the track that plays in the Spotify desktop app. It has previous, play/pause and next buttons.
- **Calendar.** Shows the next event from your Google Calendar. It reads the calendar through its secret iCal address.
- **Buddy.** The buddy talks when a new track starts, when an event is close, and once a day with a summary. Click the buddy to hear everything it knows.
- **Weather.** Shows the weather of the city you choose, with a 3-day forecast. The weather also appears as a faint picture in the background of the bubble. You can turn the background off in the menu. The weather is not a default module.
- **Pomodoro timer.** 25 minutes of work, 5 minutes of break, and a 15-minute break after four sessions. The remaining time shows next to the header while the timer runs. The buddy tells you when a phase ends.
- **Quick notes.** A notebook always at hand. Click in the text area and type. Tamia saves the text to `%APPDATA%\WidgetBureau\notes.txt` when you move the mouse away, and a few seconds after you stop typing.
- **Carousel.** Move the mouse over the widget to open it. It shows one module at a time. Use the arrows, the dots or the mouse wheel to change module.
- **Default module.** Choose the module that stays visible all the time: music or calendar. Weather and timer are carousel pages only.
- **Three languages.** French, English and Spanish. Change the language from the right-click menu.
- **Nine buddies.** Chipmunk, potato, great tit, vole, antbird (alapi), fox, Brussels Griffon, alien and Viking.
- **Your own buddy.** Right-click, then Buddy, then "Import my buddy (PNG)". Choose a PNG image, preferably with a transparent background. Tamia shrinks it to 256 pixels at most and keeps a copy in `%APPDATA%\WidgetBureau\buddies`. The copy stays even if you delete the original file. The image moves like the other buddies.
- **Placement.** Put the widget in a screen corner, in the taskbar, or drag it anywhere.
- **Exercise reminders.** An optional module shows reminders for physical exercises. It stays hidden until you turn exercises on.

## Requirements

- Windows 10 or Windows 11.
- The Spotify desktop app, if you want the music module.
- A Google Calendar with a secret iCal address, if you want the calendar module.

## Build

Windows includes the C# compiler. You do not need Visual Studio.

Open PowerShell in the folder of `WidgetBureau.cs` and run:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll /r:System.Web.Extensions.dll /out:WidgetBureau.exe WidgetBureau.cs
```

Then start `WidgetBureau.exe`. Only one copy can run at a time.

### Run without compiling an exe

A fresh unsigned `.exe` can trigger an antivirus false positive on some computers, especially in a
managed/corporate environment. As an alternative, `lancer-widget.ps1` compiles the widget in memory
(PowerShell `Add-Type`, the same C# compiler under the hood) and runs it directly inside the
PowerShell process. No `.exe` file is ever written to disk.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "lancer-widget.ps1"
```

Only one copy can run at a time here too: running it again stops the previous one first.

## Run at startup

To start Tamia automatically when you log in, run this once from the project folder:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "installer-demarrage.ps1"
```

It creates a shortcut in your Startup folder (`shell:startup`) that launches `lancer-widget.ps1`
silently at login — no `.exe`, same approach as above. To remove it later, delete `Tamia.lnk` from
your Startup folder.

## Use

Right-click the widget or its icon near the clock. The menu has these items:

| Item | What it does |
| --- | --- |
| Buddy talks | Turns the spoken announcements on or off. |
| What does the buddy say? | The buddy tells you everything now. |
| Buddy | Chooses one of the nine buddies. |
| Default module | Chooses the module that stays visible: music or calendar. |
| Language | Chooses French, English or Spanish. |
| Calendars | Adds, removes or refreshes calendars. |
| Screen corner | Chooses the corner, or the taskbar. |
| Quit | Closes the widget. |

### Move between modules

When the widget is open, it shows one module at a time. Click an icon, use the arrows or the mouse wheel to change module. You can also press F1 to F6: F1 is music, F2 calendar, F3 weather, F4 timer, F5 notes, F6 leg exercises (when they are on). These keys work only while the widget is open. When it closes, other programs get their F keys back.

### Add your calendar

1. Open Google Calendar on the web.
2. Open Settings and select your calendar in the left column.
3. Open "Integrate calendar".
4. Copy the "Secret address in iCal format".
5. In the Tamia menu, choose Calendars, then "Add a calendar", and paste the address.

Do not share this address. Anyone who has it can read your whole calendar.

## Privacy

- Tamia does not send your data to any server of its own. It has no account, no analytics and no telemetry.
- The calendar address is stored encrypted on your computer. Only your Windows account can read it. It is never part of the source code.
- Tamia reads the current track from the title of the Spotify window. It does not use the Spotify API and does not need your Spotify login.
- Settings are stored in `%APPDATA%\WidgetBureau`. The calendar address is stored in `%APPDATA%\WidgetAgenda`.
- Tamia makes two kinds of network request. It downloads your iCal address. If you choose a city, it asks Open-Meteo (a free service, no account) for the weather. The city name goes to Open-Meteo when you search. Then the coordinates of the city go to Open-Meteo for each update. The "open Google Calendar" link opens your browser.

## Test the rendering

Tamia has a screenshot mode. It draws the widget in several states without touching your settings:

```powershell
.\WidgetBureau.exe --capture C:\path\to\folder en
```

The last argument is the language: `fr`, `en` or `es`.

## Contribute

The code and its comments are in French. Issues and pull requests are welcome in French or in English.

## Code signing policy

Tamia is not signed yet. This project applies to [SignPath Foundation](https://signpath.org) for free code signing, open to maintained open-source projects.

- **Team.** [bocal-pol](https://github.com/bocal-pol) is the only maintainer, author and approver of this project. No other person has commit or signing rights.
- **Privacy.** See the [Privacy](#privacy) section above. Tamia sends no information to any system of its own. It only sends your iCal address (to fetch your calendar) and, if you set a city, its name and coordinates (to Open-Meteo, for the weather), each only when you ask for it or on a scheduled refresh you started.

Once SignPath Foundation approves this project, signed builds will carry this line: *Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)*.

## License

[MIT](LICENSE)
