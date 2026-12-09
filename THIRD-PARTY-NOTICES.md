# Third-party notices

## Place names: GeoNames

The offline place list (`src/PhotoWallpaper.Core/Geo/places.tsv.gz`) is derived from [GeoNames](https://www.geonames.org/) data ("cities1000": every place with 1,000+ people), licensed under [Creative Commons Attribution 4.0](https://creativecommons.org/licenses/by/4.0/).

It was assembled with `tools/geodata/build_places.py` from:

- `rg_cities1000.csv` in the [reverse_geocoder](https://pypi.org/project/reverse_geocoder/) package (GeoNames cities with region names resolved), and
- `cities1000.json` in the [geonamescache](https://pypi.org/project/geonamescache/) package (MIT licence), for populations.

Changes: columns reduced to latitude, longitude, name, region, country and population; coordinates rounded to 4 decimal places.

## Libraries

| Library | Licence | Used for |
|---|---|---|
| [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) | Apache 2.0 | Reading the date taken and GPS position from photos |
| [Magick.NET](https://github.com/dlemstra/Magick.NET) (ImageMagick, libheif) | Apache 2.0 / ImageMagick licence / LGPL | Decoding HEIC photos |
| [Microsoft Authentication Library (MSAL.NET)](https://github.com/AzureAD/microsoft-authentication-library-for-dotnet) and its token cache extensions | MIT | Signing in to OneDrive |
