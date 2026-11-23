---
name: website-screenshots
description: Regenerate the RomM Client website screenshots with the WebsiteScreenshots test and check every picture by eye. Use when a screen the website shows has changed, or when asked to refresh the website images.
---

# website-screenshots

The pictures come from the `WebsiteScreenshots` test in `tests/RommFrontend.Desktop.Tests`, not from hand screenshots.

## Steps

1. Read the memory note `project_website-screenshots-real-library.md` first: the images use the real library's covers and names
   (with the Xbox glyphs) and an invented identity. Never let a real account name, server address or path into a picture.
2. Pick an output folder with `ROMM_WEBSITE_SCREENSHOTS`. Set `ROMM_WEBSITE_REAL_DATA` for real covers.
   ```powershell
   $env:ROMM_WEBSITE_SCREENSHOTS = "<folder>"
   $env:ROMM_WEBSITE_REAL_DATA = "<path as in the memory note>"
   dotnet test tests/RommFrontend.Desktop.Tests --filter WebsiteScreenshots -warnaserror
   ```
3. **Look at every picture** with the Read tool. Check for: missing covers, clipped or overlapping text, wrong glyphs, a real name,
   server address or local path, empty states, stale layout. Say which you looked at.
4. Copy the accepted pictures to where the website serves them (check `src/RommClient.Web` for the existing image folder; replace
   files of the same name, do not add new names unless a page needs them).
5. Stop the website preview before building the website; it locks the program file.

## Report

List pictures changed, and any that look wrong. Remind the user that the website needs redeploying by the owner to publish the
change. Do not commit pictures with personal data.
