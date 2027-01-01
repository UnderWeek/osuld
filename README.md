# osuld

[Запуск, выбор карт и сборка на русском](Modern/README.ru.md)

The modern port lives in [Modern](Modern). Use .NET 10 to run the original UI and game on desktop.

```sh
dotnet run --project Modern/Desktop -c Release
```

On first launch, choose **English** or **Русский**, set your controls, pick a beatmap source and adjust audio. This runs once on upgrade as well and keeps your existing settings as the starting point. **Play** opens the song list. **Account** and **Multiplayer** are previews with no online functionality.

Each **Options** section opens on its own page. Use the purple back button or **Esc** to return to the section list, then again to exit Options. The green header and **Home** also return to the list. **Tab** and **Shift+Tab** switch pages.

Select **Options → General → Run setup again** below the language buttons to revisit all four steps with your current settings. Finish or press Esc on the language step to return to Options. Changes already applied are kept.

Use **Options → Beatmaps**, the **Beatmap sources** row in the song list, or **Ctrl+O** (**⌘O** on Mac) to change sources. **Choose folder** opens the system picker. Stable reads from the installation directory or `Songs`. Lazer needs its data folder with `client.realm` and `files`. Local maps default to `~/.osuld` (Windows `%USERPROFILE%\.osuld`). You can choose a different folder or use **Import .osz** to copy archives into your default library.

Type in the song list to search. Press **Enter** to select a track, **←/→** to choose a difficulty and **Enter** to play. Each osu!standard difficulty has a coloured circle, star rating and base AR. Click a circle to select it and click again to play. The original osu!stream packs retain Easy, Stream and Expert. Aim with the mouse and tap **Z/X**. Use **Ctrl+,** (**⌘,** on Mac) for key bindings, **F10** for mouse hits and **Shift+Tab** for the gameplay HUD. Press **Esc** to pause or go back, **F5** to rescan the song list and **Alt+Enter** or **F11** to toggle fullscreen.

Build [the desktop solution](Modern/osuld.slnx) or the separate [Android](Modern/Android) and [iOS](Modern/iOS) projects. The original project notes and legacy build instructions follow.

---

<p align="center">
  <img src="Artwork/osu logo white.jpg">
</p>

# osu!stream

tap, slide, hold and spin to a **beat you can feel!**

## Status

This is basically a “finished” project to me. For more information on the state and history of osu!stream, here's some further reading:

- Read my [blog post](https://blog.ppy.sh/osu-stream-2020-release/) about the final release
- ["osu!stream" on osu! wiki](https://osu.ppy.sh/help/wiki/osu!stream)
- Visit the [App Store](https://apps.apple.com/us/app/osu-stream/id436952197) or [Play Store](https://play.google.com/store/apps/details?id=sh.ppy.osustream) listing page

While contributions are welcomed I likely won’t have time to review anything too large. There are some exceptions listed below, mostly which fall under the clean-up umbrella – trying to get things into a good final state:

- Bring code standards in line with osu!lazer (using the same DotSettings configuration).
- Doing something about the amount of compile-time `#if`s in the code (especially in `using` blocks).
- Bringing the `arcade` branch up-to-date and potentially merging changes back into master.
- Documentation of any kind.
- Code quality improvements of any kind (as long as they can easily be reviewed and are guaranteed to not change behaviour). Keep individual PRs under 200 lines of change, optimally.

## Running

If you are looking to play osu!stream, the [app store](https://apps.apple.com/us/app/osu-stream/id436952197) or [play store](https://play.google.com/store/apps/details?id=sh.ppy.osustream) release is the best way to consume it.

## Building

The primary target of osu!stream is iOS. It should compile with relatively little effort via `osu!stream.sln` (tested via Visual Studio for Mac and Rider).

It will also run on desktop (tested only on windows) via `osu!stream_desktop.sln`. Note that the desktop release needs slightly differently packaged beatmaps (as it doesn't support `m4a` of released beatmaps).

In addition, there is an [arcade branch](https://github.com/ppy/osu-stream/tree/arcade) for the osu!arcade specific release. This branch really needs to be merged up-to-date with the latest master.

## Mapping

The process of mapping for osu!stream is still done via the osu! editor. I believe there was a custom build or mode in the editor to make it easier to place hitobjects at the same point in time, but should be possible out-of-the-box.

Tools for testing beatmaps are included (`StreamTester`) and there is [a branch](https://github.com/ppy/osu-stream/tree/mapper) for building a release of osu!stream with mapper-specific changes (heavily outdated and maybe not useful).

Some documentation exists [in this document](https://docs.google.com/document/d/1FYmHhRX-onR-osgTS6uHSOZuu_0JEbfRZePVySvvr9g/edit?usp=sharing) but beware that you will need some level of expertise to get the tools working and learn the process. If anyone decides to try mapping for osu!stream, I highly encourage you to contribute knowledge back in the form of pull requests to this `README` or a separate `MAPPING.md` if it gets too long.

## Licence

*osu!stream*'s code is released under the [MIT licence](https://opensource.org/licenses/MIT). Please see [the licence file](LICENCE) for more information. [tl;dr](https://tldrlegal.com/license/mit-license) you can do whatever you want as long as you include the original copyright and license notice in any copy of the software/source.

Please note that this *does not cover* the usage of the "osu!" or "ppy" branding in any software, resources, advertising or promotion, as this is protected by trademark law. As in don't go uploading builds of this without permission.

Also a word of caution that there may be exceptions to this license for specific resources included in this repository. The primary purpose of publicising this source code is for educational purposes; if you plan on using it in another way I ask that you contact me [via email](mailto:pe@ppy.sh) or [open an issue](https://github.com/ppy/osu-stream/issues) first!
