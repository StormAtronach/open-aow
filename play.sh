#!/bin/sh
cd "$(dirname "$0")" || exit
dotnet run -c Release --project src/Aow -- "$@"
