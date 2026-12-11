#!/usr/bin/env bash
# 生成划词朗读 setup 安装包：先发布 win-x64 单文件（需要 .NET 8 Desktop Runtime，和以前的单文件 exe 一样），再打 NSIS 安装包。
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
if [[ -x "${HOME}/.dotnet/dotnet" ]]; then
  export DOTNET_ROOT="${HOME}/.dotnet"
  export PATH="${HOME}/.dotnet:${PATH}"
fi
VERSION="${VERSION:-0.2.4}"

OUT="${ROOT}/artifacts/win-x64"
STAGE="${ROOT}/artifacts/stage"
rm -rf "${OUT}" "${STAGE}"
dotnet publish src/HuaciLangdu/HuaciLangdu.csproj \
  -c Release \
  -r win-x64 \
  --self-contained false \
  -p:PublishSingleFile=true \
  -o "${OUT}"

mkdir -p "${STAGE}"
cp "${OUT}/HuaciLangdu.exe" "${STAGE}/HuaciLangdu.exe"
cp "${ROOT}/packaging/README.txt" "${STAGE}/README.txt"

mkdir -p "${ROOT}/artifacts"
SETUP="${ROOT}/artifacts/HuaciLangdu-v${VERSION}-x64-setup.exe"
rm -f "${SETUP}"
makensis -INPUTCHARSET UTF8 \
  -DVERSION="${VERSION}" \
  -DSTAGE="${STAGE}" \
  -DOUT="${SETUP}" \
  "${ROOT}/packaging/huaci-langdu.nsi"
python3 "${ROOT}/packaging/check-setup.py" "${SETUP}"
