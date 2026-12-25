<img src="src/RepairCheck.App/logo.png" width="40" alt="">

# Repair Check

Records which parts are inside a Windows laptop before a repair and compares them when you get it back.
Each part is shown as same, same model, changed, missing or not known.
It can also check a used laptop before you buy it.

![Record before the repair, compare after it](docs/demo.gif)

*Simulated example with made-up parts.*

**[Download the latest version](https://github.com/Husnexa/Husnexa-Repair-Check/releases/latest)** (free, English and Urdu)

## Use

`RepairCheck.exe` is one file for 64-bit Windows 10 and 11. Nothing to install, no admin rights and no account.
It works without internet. Light and dark theme.

- **Before repair**: save the record, copy the file to your phone and keep the check code.
- **After repair**: open the record from your phone, type the code and compare.
- **Check a laptop before you buy it**: see its parts and battery wear, plus hours, wear and errors for NVMe SSDs.

If Windows shows "Windows protected your PC", choose **More info**, then **Run anyway**. The app is not code-signed.

Any result can be saved as a web page to print or send. The page never shows more than half of a serial number, and at most four characters.
The record itself holds the full numbers, so keep it private.

## Updates

When the app opens, it asks GitHub whether a newer version is out and tells you. **Update** fetches it, checks it against the
checksum on GitHub and opens the new version. That question is the only thing the app sends, and it holds nothing about your
laptop. You can turn it off at the bottom of the start page.

## Screenshots

All parts and numbers in these pictures are made up.

| Start | Record saved |
|---|---|
| ![Start page](docs/home.png) | ![Record saved](docs/simulated-saved.png) |

| Result after a repair | Used laptop check |
|---|---|
| ![Result](docs/simulated-ram-changed.png) | ![Used laptop check](docs/simulated-buy.png) |

| Dark theme | Urdu |
|---|---|
| ![Result in the dark theme](docs/simulated-dark.png) | ![Result in Urdu](docs/simulated-urdu.png) |

## Limits

- It compares what parts report about themselves. A chip can be programmed to report something else.
- Many laptops give no usable serial number for some parts, above all for memory that is soldered to the board.
- "Same model" means that a swap for the same model would not be noticed. Processors, graphics chips and most screens never give more than that.
- On some laptops the main board only reports the laptop's serial number, which can be copied to a new board.
- The seal inside the record finds damage and simple edits. A careful editor can make a new seal, so only the check code
  (or a copy of the file) kept away from the laptop shows that the record is the original.
- The app itself could be replaced on the laptop. Use a fresh copy for the second check.
- It was tested on one real laptop and on simulated answers of other makers' laptops, not yet on a laptop with a physically swapped part.
- It cannot see swapped cases, keyboards, speakers, cameras or damaged parts, and it never says who changed a part or why.

## Build

    dotnet test
    dotnet publish src/RepairCheck.App -c Release -p:OneFile=true -o dist

`RepairCheck.exe --demo ram`, `--demo same` and `--demo buy` show simulated results.
English and Urdu are built in. To add a language, add `src/RepairCheck.Core/Lang/xx.json` with the same keys as `en.json`.

## Support

Questions, problems or ideas: email **[support@husnexa.pk](mailto:support@husnexa.pk)** or [open an issue](https://github.com/Husnexa/Husnexa-Repair-Check/issues).

Website: **[husnexa.pk/apps/repair-check](https://husnexa.pk/apps/repair-check/)**

## License

[MIT](LICENSE) © 2026 M. Husnan (Husnexa)

<img src="src/RepairCheck.App/hx.png" height="22" alt="HX"> Crafted by **M. Husnan**
