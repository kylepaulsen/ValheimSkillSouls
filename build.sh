#!/usr/bin/env bash
set -euo pipefail

PROJECT_NAME="SkillSouls"
DEFAULT_TASK="buildinstall"
DEFAULT_CONFIG="Debug"
TARGET_FRAMEWORK="net48"
RUNTIME_ID="win-x64"

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$SCRIPT_DIR/$PROJECT_NAME"
LIBS_DIR="/c/Program Files (x86)/Steam/steamapps/common/Valheim/valheim_Data/Managed"
PLUGINS_DIR="/c/Program Files (x86)/Steam/steamapps/common/Valheim/BepInEx/plugins"

resolve_config() {
  local config="$DEFAULT_CONFIG"
  local passthrough=()

  for arg in "$@"; do
    case "$arg" in
      --release|release)
        config="Release"
        ;;
      --debug|debug)
        config="Debug"
        ;;
      *)
        passthrough+=("$arg")
        ;;
    esac
  done

  CONFIG="$config"
  EXTRA_ARGS=("${passthrough[@]}")
}

# TASKS ==============================

setup() {
  echo "==> Copying libs..."
  mkdir -p "$SCRIPT_DIR/libs"
  cp "$LIBS_DIR"/*.dll "$SCRIPT_DIR/libs/"
}

build() {
  local CONFIG=""
  local EXTRA_ARGS=()
  resolve_config "$@"

  echo "==> Building Project ($CONFIG)..."
  dotnet build "$PROJECT_DIR/$PROJECT_NAME.csproj" -c "$CONFIG" "${EXTRA_ARGS[@]+"${EXTRA_ARGS[@]}"}"
}

clean() {
  echo "==> Removing bin and obj directories..."
  rm -rf "$PROJECT_DIR/bin" "$PROJECT_DIR/obj" "$@"
}

install() {
  local CONFIG=""
  resolve_config "$@"

  local dll_path="$PROJECT_DIR/bin/$CONFIG/$TARGET_FRAMEWORK/$RUNTIME_ID/$PROJECT_NAME.dll"

  if [[ ! -f "$dll_path" ]]; then
    echo "Error: Built DLL not found at: $dll_path" >&2
    echo "Run './build.sh build' (or with --release) first." >&2
    exit 1
  fi

  echo "==> Installing $CONFIG plugin DLL to plugins folder..."
  mkdir -p "$PLUGINS_DIR"
  cp -f "$dll_path" "$PLUGINS_DIR/"
  echo "Copied: $dll_path -> $PLUGINS_DIR/$PROJECT_NAME.dll"
}

buildinstall() {
  build "$@"
  install "$@"
}

run_task() {
  local name="$1"
  shift

  if declare -F "$name" >/dev/null; then
    "$name" "$@"
  else
    echo "Error: Unknown task func '$name'" >&2
    exit 1
  fi
}

if [[ $# -eq 0 ]]; then
  run_task "$DEFAULT_TASK"
else
  run_task "$@"
fi
