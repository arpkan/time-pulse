# Microsoft Store listing (draft)

> **DRAFT, not submitted.** Limits checked on Microsoft Learn on 31 December 2026.

## Text to paste

**Product name:** Snap365 TimePulse (reserved in Partner Center)

**Short description** (shown first, best under 270 characters)

> Three world clocks, live weather and a colorful visual timer in one small floating window. Press Ctrl+Alt+T to show or hide it. Free and open source, with no account and no ads.

**Description** (up to 10,000 characters)

> TimePulse keeps the time that matters to you in one small window on your desktop.
>
> WORLD CLOCKS
> See three cities at a glance, with the hour difference and a marker when it is already tomorrow there. Choose from 60 built-in cities, or search online for others. Show the clocks as a grid or as rows.
>
> LIVE WEATHER
> See the current temperature and conditions for each city. Click a temperature to switch between °C and °F. You can turn the weather off at any time.
>
> VISUAL TIMER
> A large ring counts down and changes from green to blue, amber and red as time runs out, so one glance is enough. Start with ready-made presets for breaks, sprints and focus sessions with repeating breaks, or create your own of up to 3 hours. Choose from three sounds, or none.
>
> OUT OF YOUR WAY
> TimePulse lives in the notification area next to the Windows clock. Press Ctrl+Alt+T to show or hide it, keep it on top of other windows, resize it, and use light, dark or automatic colors. It can start with Windows if you turn that on.
>
> PRIVATE BY DESIGN
> No account, no ads and no analytics. Your settings stay on your PC. Weather and online city search use Open-Meteo, which receives the coordinates of your chosen cities or the text you search for.
>
> TimePulse is free and open source under the MIT License.
>
> Weather data by Open-Meteo.com (CC BY 4.0): https://open-meteo.com/

**Product features** (one per line, no bullets, up to 200 characters each)

```text
Three world clocks with hour differences and next-day markers
60 built-in cities, plus online city search
Live weather for each city, in °C or °F, which you can turn off
Visual timer that changes color as time runs out
Your own timer presets, including focus sessions with breaks
Show or hide from anywhere with Ctrl+Alt+T
Light, dark and automatic colors
Runs natively on both Intel/AMD and Arm PCs
No account, no ads, no analytics
```

**Search terms** (up to 7)

```text
world clock
time zones
timer
countdown
pomodoro
desktop widget
weather
```

**What's new:** leave empty for the first version.

**Category (suggestion):** Productivity

**Price:** Free

## Notes for certification

> TimePulse needs no sign-in. It starts as a small floating window with no taskbar button. Its icon is in the notification area (it may be behind the ^ arrow). Press Ctrl+Alt+T, or click that icon, to show or hide the window. To close the app, right-click the icon and choose Exit. Weather and online city search need an internet connection; clocks and timers work offline.

**Why the app needs `runFullTrust`** (Partner Center asks for this under Submission options)

> TimePulse is an existing .NET 8 WPF desktop app, packaged as a full-trust desktop app. It uses standard Win32 features: a notification area icon, one global hotkey (Ctrl+Alt+T, which can be turned off) and an always-on-top borderless window that restores its position on multiple monitors. It does not run as administrator, install drivers or services, or change system settings.

## Images

Microsoft requires at least one screenshot and suggests four or more. They must be PNG and at least **1366 x 768** pixels. The pictures in `assets/` are too small to use.

Use a plain desktop background with the widget large and near the middle. Keep the bottom third free of important detail. Add no extra logos or slogans. Use neutral cities such as Berlin, Bangkok and New York, not your own town, and check that no private windows or files are visible.

| # | Show | Caption (up to 200 characters) |
| --- | --- | --- |
| 1 | Dark mode, grid, timer running in green | Three world clocks, live weather and a visual timer in one small window |
| 2 | Light mode, row layout, timer in amber | The ring changes color as time runs out |
| 3 | City search open | Choose from 60 cities, or search online |
| 4 | New preset window open | Make your own timers for breaks, sprints and focus sessions |
| 5 | Settings open, "Show Weather" visible | Pick what you see, and turn the weather off if you like |

**Store icon:** `dist/msix/TimePulse-store-icon-300x300.png` (300 x 300, made by `build-msix.ps1`).

## Still needed before submitting

- [x] Reserve the name Snap365 TimePulse in Partner Center
- [x] Copy the three Product identity values into `packaging/store-identity.json` and rebuild
- [ ] Publish the privacy policy and add its web address
- [ ] Add the support contact: apps@snap365.co
- [ ] Take the screenshots
- [ ] Answer the age rating questions
- [ ] Upload `TimePulse-<version>.msixbundle` (the name must not contain `PLACEHOLDER`)
- [ ] Submit within three months of reserving the name, or Microsoft may release it (exact date in Partner Center)
