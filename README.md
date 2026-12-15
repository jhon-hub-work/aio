# AIO

**All in one:** put your files into one `.aio`, and every upload box gets the right one in the right
format. Version 1 holds a photo, a resume and a portfolio; more kinds are planned. MIT license.
It is a plain zip plus `manifest.json`. **It is not encrypted: anyone who gets your `.aio` can open it.**

Windows only for now.

## Build

    ./app/build.ps1        # uses the C# compiler that ships with Windows

## Make your .aio

1. Run `app/Aio.exe`.
2. Drop files on the boxes. Resume needs both a PDF and a DOCX. The portfolio page must be one
   self-contained `.html`.
3. Press **Save .aio**. The app adds JPG/PNG copies of the photo and a PDF of the portfolio (made with Edge).

Each card shows a small picture of its file; click it to see every page. An HTML portfolio is shown as
its PDF copy. A resume shows the PDF (a DOCX has no picture).

## Use it

- **App:** open the `.aio`, drag a format button (PDF, JPG, ...) onto a site, a folder or an email.
  Enter on a button copies the file. The app keeps unpacked copies in `%TEMP%\aio-files` so uploads
  still work after you close it; copies older than 7 days are removed the next time it starts.
- **Brave/Chrome/Edge helper:** open `brave://extensions`, turn on Developer mode, **Load unpacked**,
  pick the `extension` folder. Then drag the `.aio` onto an upload box, or press the site's Upload button
  and pick the `.aio`. The helper attaches the matching file and names it. It never presses Submit, but some sites upload as soon as a file is attached.

Tell Windows about `.aio` (icon, double-click, Default apps, Start search): `./app/register.ps1`
(undo with `-Remove`). Run it again if you move the folder. `app/make-icon.ps1` redraws the icon.

## Test

    node test/test.js      # needs Node 22+, Brave and Edge

## Known limits

- Custom drop zones may ignore the helper. Use the app there.
- A site whose upload button hides inside a *closed* shadow root, or uses `showOpenFilePicker`, is not
  covered: picking the `.aio` there sends the whole file. Drag it onto the box instead, or use the app.
- File size and photo dimension limits are not handled.
- The helper swaps every dropped or picked `.aio`. To upload the `.aio` itself (a backup, say), turn the helper off.
