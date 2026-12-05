# ctm-mediaelement-windows-fullscreen-click-repro

On Windows, the full-screen button of `CommunityToolkit.Maui.MediaElement` chooses between enter and leave by looking at the window, not at the video. When the app puts its own window in or out of full screen (a kiosk app, its own full-screen key), the button does the opposite of what it shows.

- CI: [run 47469199049](https://github.com/TheCodeTraveler/ctm-mediaelement-windows-fullscreen-click-repro/actions/runs/47469199049) (green: both jobs pass)
- Issue: [CommunityToolkit/Maui#3498](https://github.com/CommunityToolkit/Maui/issues/3498)

## Run it

On Windows x64, with the .NET SDK from `global.json` and the MAUI workload (`dotnet workload install maui`):

```powershell
.\eng\repro.ps1
```

It builds the app, runs the three scenarios and checks the results. It passes when both bug scenarios show the bug and the control is correct; otherwise it exits with 1.

## Try it by hand

Build with `.\eng\repro.ps1 -Phase Build`, then start `bin\Release\app\FullScreenClickRepro.exe`.

1. **The app runs full screen.** Click "Make the window full screen (as a kiosk app does)". Then click the video's full-screen button in the playback controls (it shows the "enter full screen" icon).
   - Observed: the window leaves full screen, and the video stays small in the page.
   - Expected: the video fills the screen, and the window stays full screen.
2. **The app restores its window.** Restart the app. Click "Restore the window in 5 seconds", then at once click the video's full-screen button. After 5 seconds the app restores its window; the video still fills the screen and the button offers to leave. Click it.
   - Observed: the window goes back to full screen, and the video stays full screen. Leaving takes a second click.
   - Expected: one click puts the video back in the page, and the window stays as the app left it.

## Scenarios

The app tests itself at startup when `REPRO_SCENARIO` is set. It finds MediaElement's `FullWindowButton` in the transport controls and clicks it through UI Automation (`IInvokeProvider.Invoke`, as Narrator does). After each step it writes the window's presenter (`AppWindow.Presenter.Kind`), where the video is (in the page, or in MediaElement's full-screen popup), the video and screen sizes, the button's icon and the clicks it received to `results/<scenario>/results.json`.

| Scenario | What the app does | Observed with 12.0.0 (checked by CI) | Expected |
| --- | --- | --- | --- |
| `app-full-screen` | `AppWindow.SetPresenter(FullScreen)`, then 3 clicks | Click 1: window windowed, video in the page. Click 2: full screen, video full screen. Click 3: windowed. | Click 1: video full screen, window stays full screen. Click 2: video in the page, window still full screen. |
| `app-restores-window` | 1 click, then `AppWindow.SetPresenter(Default)`, then 2 clicks | Click 2: window full screen again, video still full screen. Click 3: windowed, video in the page. | Click 2: video in the page, window stays windowed. |
| `control` | 2 clicks, never touches the window | Click 1: full screen, video full screen. Click 2: windowed, video in the page. | Same (correct). |

The workflow has two jobs:

- **Reproduce the bug** runs `app-full-screen` and `app-restores-window` and passes only if both show the bug.
- **Control** runs `control` and passes only if it is correct.

The workflow is green only when both jobs pass. A scenario without `results.json` fails. A click counts only if the button received it and it changed something. The job summary lists expected and observed values for every step.

There is no fix in user code: the button's click handler is internal to MediaElement.

## Versions

`CommunityToolkit.Maui.MediaElement` 12.0.0, `Microsoft.Maui.Controls` 11.0.10, Windows App SDK 2.5.1 (unpackaged, self-contained), `windows-2025` runner. Each run writes the exact SDK, workload and package versions to `results/versions.txt` and the job summary.

The same code is on `main` at `795741aa43838eee97f4589ed1147da48410bed9`. There the icon follows the video (CommunityToolkit/Maui#3479), but the click still follows the window.

## Root cause

`MauiMediaElement.OnFullScreenButtonClick` branches on `appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen` ([12.0.0, L203](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/Views/MauiMediaElement.windows.cs#L203)).

- Window full screen and video in the page: it sets the default presenter and returns without moving the video ([L203-L210](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/Views/MauiMediaElement.windows.cs#L203-L210)).
- Window not full screen and video full screen: it sets the full-screen presenter and returns without moving the video ([L223-L232](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/Views/MauiMediaElement.windows.cs#L223-L232)).

The upstream issue has the recommended fix: choose the action by where the video is, and restore the window's presenter on leave only if the button changed it.
