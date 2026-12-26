#!/bin/bash
# Builds the widget extension and the libraries for the Live Activity and the AI of the iPhone and puts them into the built app.
#   build.sh <the .app folder> [iphoneos | iphonesimulator]
# Used by the IPA workflow and by the simulator check, so both have the same parts. Nothing is signed here.
set -euo pipefail
APP=$(cd "$1" && pwd); SDK=${2:-iphoneos}
SRC=$(cd "$(dirname "$0")" && pwd); OUT=$(mktemp -d)
ARCH=$(lipo -archs "$APP/$(/usr/libexec/PlistBuddy -c "Print :CFBundleExecutable" "$APP/Info.plist")")   # as the app: x86_64 in the simulator of an Intel Mac
command -v xcodegen >/dev/null || brew install xcodegen
# XcodeGen writes the project from project.yml: a real Xcode build of the extension
xcodegen generate --spec "$SRC/project.yml" --project "$SRC"
for TARGET in BibleStudyWidget BibleStudyLive BibleStudyAi; do
  xcodebuild -quiet -project "$SRC/BibleStudyWidget.xcodeproj" -target $TARGET -configuration Release -sdk "$SDK" -arch "$ARCH" \
    CODE_SIGNING_ALLOWED=NO SYMROOT="$OUT" build
done
EXT="$APP/PlugIns/BibleStudyWidget.appex"; LIB="$APP/Frameworks/BibleStudyLive.framework"; AI="$APP/Frameworks/BibleStudyAi.framework"
rm -rf "$EXT" "$LIB" "$AI"; mkdir -p "$APP/PlugIns" "$APP/Frameworks"
cp -R "$OUT/Release-$SDK/BibleStudyWidget.appex" "$EXT"
cp -R "$OUT/Release-$SDK/BibleStudyLive.framework" "$LIB"
cp -R "$OUT/Release-$SDK/BibleStudyAi.framework" "$AI"
rm -rf "$LIB/Modules" "$LIB/Headers" "$AI/Modules" "$AI/Headers"   # for programmers only
# all carry the version numbers of the app
SHORT=$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" "$APP/Info.plist")
BUILD=$(/usr/libexec/PlistBuddy -c "Print :CFBundleVersion" "$APP/Info.plist")
for P in "$EXT" "$LIB" "$AI"; do
  /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $SHORT" -c "Set :CFBundleVersion $BUILD" "$P/Info.plist"
  plutil -lint "$P/Info.plist"
done
if [ "$SDK" = iphonesimulator ]; then
  /usr/libexec/PlistBuddy -c "Set :CFBundleSupportedPlatforms:0 iPhoneSimulator" -c "Set :DTPlatformName iphonesimulator" "$EXT/Info.plist"
fi
plutil -p "$EXT/Info.plist"
otool -l "$EXT/BibleStudyWidget" | grep -A4 -E "LC_BUILD_VERSION|LC_MAIN" || true
otool -L "$LIB/BibleStudyLive"; otool -L "$AI/BibleStudyAi"
ls -la "$EXT" "$LIB" "$AI"
