# Snap365 TimePulse privacy policy

**Effective date:** 31 December 2026  
**Publisher:** Snap365  
**Contact:** <apps@snap365.co>

This policy covers the TimePulse app for Windows, called Snap365 TimePulse in the Microsoft Store.

## Short version

- TimePulse has no account, no ads and no analytics.
- Your settings stay on your PC.
- The weather and city search features contact one outside service, Open-Meteo. You can turn the weather off.

## What TimePulse stores on your PC

| Data | Why |
| --- | --- |
| The cities you pick: name, time zone and coordinates | To show clocks and weather |
| Your timer presets and app preferences | To remember how you set up the app |
| Window position, size and scale for each screen | To reopen where you left it |
| The last weather results | To show weather for a while when you are offline |

These are two ordinary files, `timepulse-settings.json` and `timepulse-weather-cache.json`. They are not encrypted, and the publisher never receives them. Where they are:

- **Microsoft Store version:** the app's private data folder in your Windows user profile. Windows deletes it when you uninstall TimePulse.
- **Portable version:** next to `TimePulse.exe`.
- **Inside SnapDeck:** in SnapDeck's data folder.

## What TimePulse sends over the internet

TimePulse contacts only Open-Meteo, over an encrypted (HTTPS) connection.

**Weather** (on by default)

- **Sent:** the coordinates of the cities shown in the app, up to three.
- **When:** when the app starts, about every 30 minutes, when your PC wakes from sleep, when you change a city, when you turn the weather on, and when you choose "Refresh Weather Now".

**City search**

- **Sent:** the text you type in the city search box, once it has three or more letters.
- **When:** shortly after you pause typing. This also happens when the weather is turned off.

As with any internet request, Open-Meteo also receives your IP address. The request also names the app ("TimePulse").

TimePulse does not use Windows location services or GPS. On first start it picks a first city from your Windows time zone setting. If you choose the city you live in, its coordinates are sent for the weather.

### About Open-Meteo

Open-Meteo is run by OpenMeteo GmbH in Switzerland. Its privacy notice says it may process IP addresses for technical reasons and deletes its server log files after 90 days. Read it at <https://open-meteo.com/en/terms>.

## What the publisher receives

TimePulse itself sends nothing to the publisher. If you install it from the Microsoft Store, Microsoft may give the publisher statistics such as install numbers and crash reports. Microsoft's own privacy statement covers that: <https://privacy.microsoft.com/privacystatement>.

Your data is never sold or used for advertising.

## Your choices

- **Stop automatic weather requests:** turn off **Show Weather** in Settings. After that, TimePulse contacts Open-Meteo only if you search for a city or choose "Refresh Weather Now".
- **See or change your data:** open Settings in the app, or open the files listed above.
- **Delete your data:** uninstall the Microsoft Store version, or delete the two files of the portable version.
- **Ask about your rights:** use the contact above. The publisher holds no data about you from the app. For server logs, contact Open-Meteo.

## Children

TimePulse is a general-purpose tool. It does not ask for a name, age or any contact details.

## Changes

If TimePulse starts to handle data differently, this page will be updated and the date at the top will change.
