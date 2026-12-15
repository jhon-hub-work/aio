# AIO: all your files in one file

Put your files into one `.aio` file. An upload box then gets the correct file in the correct type.

**AIO is for Windows now. Mac and Linux come later.**

![The AIO window with four files: Photo, Resume, Portfolio and Activity report](docs/window.png)

## Install

1. Download `Aio.exe` from the [Releases page](https://github.com/jhon-hub-work/aio/releases).
2. Open `Aio.exe`.
3. If Windows shows "Windows protected your PC", press **More info**.
4. Press **Run anyway**. Windows shows this because AIO has no paid certificate.
5. Press **Yes** to install.

To remove AIO, open **Settings > Apps > Installed apps**. Find **AIO** and press **Uninstall**.

## Make your AIO file

1. Open AIO from the Start menu.
2. Drag a file onto **Photo**, **Resume** or **Portfolio**.
3. Press **+ Add file** for other files, for example an activity report.
4. To change a name, press **•••**, then **Rename**.
5. Press **Save**.

The name of each file is important. An upload box that asks for a "Resume" gets your **Resume** file.
If AIO is not sure, it asks you.

AIO makes JPG and PNG copies of pictures. It makes a PDF copy of a web page (`.html`).

## Use your AIO file

**With the AIO program:** drag a format button (**PDF**, **JPG**) onto a website, a folder or an email.

**With the browser helper** (Brave, Chrome or Edge), add the helper one time:

1. Open `brave://extensions` (or `chrome://extensions`).
2. Set **Developer mode** to on.
3. Press **Load unpacked**.
4. Paste `%LOCALAPPDATA%\Programs\AIO\extension` and press **Enter**.

Then drag your `.aio` onto an upload box. You can also press the upload button and select the `.aio`.
The helper does not send the form. But some websites upload a file immediately when you add it.

## Before you share

**An `.aio` file is not locked.** A person who has your `.aio` file can open all the files in it.

## Limits

- Some websites do not take files from the helper. Use the AIO program there.
- Some special upload buttons can send the full `.aio` file. Drag the file onto the box instead.
- AIO does not check file size limits or photo size limits.
- To upload the `.aio` file itself, turn off the helper.

## For developers

    ./app/build.ps1        # builds app/Aio.exe with the C# compiler in Windows
    node test/test.js      # needs Node 22+, Brave and Edge

- An `.aio` file is a zip with `manifest.json`:
  `{"version":2,"items":[{"name":"Resume","files":["Resume/cv.pdf"]}]}`. Version 1 files still open.
- `Aio.exe --install` and `--uninstall` work without questions. Install is for the current user only.
- "Special upload buttons" above: inputs inside a closed shadow root, and `showOpenFilePicker`.
- The app keeps unpacked copies in `%TEMP%\aio-files`, so uploads work after you close it.
  It removes copies older than 7 days when it starts.

MIT license.
