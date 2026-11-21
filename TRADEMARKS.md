# Trade marks and branding

"OPDSy" and "BinaryMeadow", and the OPDSy name, logo and icon, are trade marks of BinaryMeadow. The source code in this repository is licensed under the [Apache License 2.0](LICENSE), which (section 6) grants no rights to use these marks.

## What you can do

- Use, modify and redistribute the source code under the Apache License 2.0.
- Say that your build or service is "based on OPDSy Server" or "compatible with the OPDSy app", as long as it is clear that it is not an official BinaryMeadow build.

## What you cannot do

- Use the files in [`branding/opdsy/`](branding/opdsy/) outside official builds published from `github.com/BinaryMeadow/opdsy-server`. They are all rights reserved and excluded from the Apache License.
- Name your fork, build, container image, package or hosted service "OPDSy", or use a name or logo likely to be confused with it.

## Rebranding a fork

Builds use the neutral placeholder set in [`branding/placeholder/`](branding/placeholder/) unless told otherwise, so a fork needs no code changes. To use your own assets, provide a folder with the same file names (`icon.png`, `favicon.png`, `splash-icon.png`) and build with the command below. The admin interface header shows `icon.svg` if the folder has one, otherwise a tightly cropped `logo.png`, otherwise `icon.png`.

```sh
dotnet publish src/Opdsy.Server.Host -p:OpdsyBrandingPath=/path/to/your/branding/
```

Official BinaryMeadow builds use `-p:OpdsyBranding=opdsy`.

If you are unsure whether a use is allowed, open a discussion before publishing.
