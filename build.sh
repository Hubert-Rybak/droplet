#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p dist
dotnet restore adapter --locked-mode
dotnet publish adapter -c Release --no-restore -o "$PWD/dist" -p:UseAppHost=false
cp LICENSE THIRD-PARTY-NOTICES dist/
BLOOD_CPU=generic blood build --release -o dist/droplet
