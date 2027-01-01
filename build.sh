#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p dist
dotnet restore adapter --locked-mode
publish="$PWD/adapter/bin/Release/net10.0/linux-x64/publish"
dotnet publish adapter -c Release --no-restore -o "$publish"
install -m 755 "$publish/Droplet.IL" dist/droplet-il

cat "$publish/LICENSE.TXT" "$publish/THIRD-PARTY-NOTICES.TXT" > dist/DOTNET-NOTICES
cp LICENSE THIRD-PARTY-NOTICES dist/
BLOOD_CPU=generic blood build --release -o dist/droplet
