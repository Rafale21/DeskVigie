# DeskVigie for Linux 1.5.12

Both packages use the same Python and GTK 3 code in `usr/share/deskvigie`. Run the following commands from this directory.

## Linux Mint

With dpkg installed, build the local package with

```sh
sh build-deb.sh
```

## Arch Linux

With base-devel installed, use a regular user account to run

```sh
makepkg -s
```

## Run from source

With the dependencies listed in [control](control) or [PKGBUILD](PKGBUILD) installed, run

```sh
/usr/bin/python3 -B usr/share/deskvigie/main.py
```

Automatic startup requires the installed launcher. See the [French user guide](usr/share/deskvigie/Guide.txt) for widget settings and troubleshooting.
