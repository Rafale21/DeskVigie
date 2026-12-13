#!/bin/sh
set -eu
cd "$(dirname "$0")"
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
mkdir "$stage/DEBIAN"
cp control "$stage/DEBIAN/control"
cp -R usr "$stage/"
chmod 755 "$stage/usr/bin/deskvigie" "$stage" "$stage/DEBIAN"
version=$(awk '/^Version:/{print $2}' control)
dpkg-deb --root-owner-group -Zxz --build "$stage" "deskvigie_${version}_all.deb"
