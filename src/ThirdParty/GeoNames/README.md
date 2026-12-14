# Offline city index

Source: [GeoNames](https://www.geonames.org/), [data downloads](https://download.geonames.org/export/dump/). Data licensed under [Creative Commons Attribution 4.0](https://creativecommons.org/licenses/by/4.0/). GeoNames provides these data without warranty.

The city index in RELAY is an adaptation. Only populated point coordinates and labels are stored. For the China extract, points are thinned to one sample per city per 0.05 degree grid cell, assigned the enclosing administrative city name, and some older names are normalized. Elsewhere the index uses nearby settlements from the global cities1000 file, with selected Chinese labels. Names are approximate and do not identify an address or certify an administrative boundary.

The compiled application embeds cities.bin. Ordinary builds need no download. To regenerate the index with Node.js, unpack both files below into a working directory and run `node build-cities.cjs <working-directory>`. Output is written next to the script.

- [cities1000.zip](https://download.geonames.org/export/dump/cities1000.zip) SHA-256 `E5B0046D6272E81A0A20B16E4157166F0033972677417FE8891ACABF81AF9B58`
- [CN.zip](https://download.geonames.org/export/dump/CN.zip) SHA-256 `E42E53F4586817867A5DBD760C3EF6B2B71229A99B17BEA4338EAE4D291E8C6E`

The public download files change over time. This source bundle includes the exact derived index used at build time.
