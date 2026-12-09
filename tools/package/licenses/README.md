# Licence texts for packages that ship none

`tools/package/notices.mjs` builds `licenses/THIRD-PARTY-NOTICES.txt` for the release zip from the licence files inside each npm and NuGet package (PR15-P2-3). A few packages carry no licence file, so their text is kept here. The packaging fails for any other package whose text it cannot find.

| File | Used for | Source |
| --- | --- | --- |
| `react-compiler-runtime-LICENSE.txt` | npm `react-compiler-runtime` (MIT, no LICENSE in the package) | The MIT licence of its repository, facebook/react, as shipped in the `react` package. |
| `MIT-template.txt` | NuGet packages whose nuspec gives the `MIT` licence expression and no file (Humanizer.Core) | The MIT licence text; `{copyright}` is filled from the nuspec `<copyright>`. |
