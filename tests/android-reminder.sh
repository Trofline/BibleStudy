#!/usr/bin/env bash
# The reminder to read on a real Android (emulator, needs KVM): the app is opened once with a time a few minutes ahead and is then ended.
# At that time Android has to show the notification by itself.
# Usage: tests/android-reminder.sh path/to/app-Signed.apk
set -euo pipefail
APK=$1; PKG=de.trofline.biblestudy
SDK=${ANDROID_HOME:-$ANDROID_SDK_ROOT}
IMAGE="system-images;android-35;google_apis;x86_64"   # (not the Play one: the settings are written as root)
export PATH="$SDK/cmdline-tools/latest/bin:$SDK/platform-tools:$SDK/emulator:$PATH"
export ANDROID_AVD_HOME=${ANDROID_AVD_HOME:-$HOME/.android/avd}   # (else avdmanager and the emulator may look in different folders)
mkdir -p "$ANDROID_AVD_HOME"
[ -w /dev/kvm ] || sudo chmod 666 /dev/kvm
yes | sdkmanager --install emulator platform-tools "$IMAGE" > /dev/null || true
echo no | avdmanager create avd -f -n reminder -k "$IMAGE" -d pixel_6 > /dev/null
emulator -avd reminder -no-window -no-audio -no-boot-anim -no-snapshot -gpu swiftshader_indirect -memory 3072 > /tmp/emulator.log 2>&1 &
EMU=$!
trap 'adb emu kill > /dev/null 2>&1 || true' EXIT
for _ in $(seq 150); do
  [ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break
  kill -0 $EMU 2>/dev/null || break
  sleep 2
done
[ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] || { echo "::error::the emulator did not start"; df -h "$HOME"; tail -40 /tmp/emulator.log; exit 1; }
# just after the start the connection can still drop once ("unable to connect for root: closed"): ask again, up to a minute
for _ in $(seq 20); do adb root && break; sleep 3; adb wait-for-device; done
sleep 3; adb wait-for-device
[ "$(adb shell id -u | tr -d '\r')" = 0 ] || { echo "::error::no root on the emulator"; exit 1; }
adb install "$APK"
adb shell pm grant $PKG android.permission.POST_NOTIFICATIONS
fail() { echo "::error::$1"; adb logcat -d | grep -E "\[remind\]|AndroidRuntime|FATAL" | tail -40; exit 1; }
now() { adb shell date +%H:%M | tr -d '\r'; }
shown() { adb shell dumpsys notification --noredact | grep -q "NotificationRecord.*pkg=$PKG"; }

# the first run makes the data folder; the settings go beside what it wrote
adb shell monkey -p $PKG -c android.intent.category.LAUNCHER 1 > /dev/null; sleep 20
adb shell am force-stop $PKG
FILES=/data/data/$PKG/files
adb shell "find $FILES -maxdepth 4 | head -30"
VER=$(adb shell dumpsys package $PKG | sed -n 's/.*versionName=//p' | head -1 | tr -d '\r')
OWNER=$(adb shell stat -c %U:%G $FILES | tr -d '\r')
DATA=${DATA_DIR:-$FILES/BibleStudy}
AT=$(date -d "$(now) 4 minutes" +%H:%M)
echo "{\"LastSeenVersion\":\"$VER\",\"TermsAccepted\":\"1|2026-01-01\",\"Language\":\"en\",\"SetupDone\":true,\"SourcesNoticeSeen\":\"1\",\"TourPending\":false,\"BackupAsked\":true,\"TabToursAsked\":true,\"TabToursOff\":true,\"DeepTourOffered\":true,\"ReadGesturesSeen\":true,\"ReadingReminder\":true,\"ReminderTime\":\"$AT\",\"ReminderAsked\":true}" > /tmp/settings.json
adb shell mkdir -p "$DATA"; adb push /tmp/settings.json "$DATA/settings.json" > /dev/null
adb shell "chown -R $OWNER $DATA; restorecon -R $DATA"
adb logcat -c
adb shell monkey -p $PKG -c android.intent.category.LAUNCHER 1 > /dev/null
for _ in $(seq 60); do adb logcat -d | grep -q "\[remind\] planned: .* $AT" && break; sleep 2; done
adb logcat -d | grep -q "\[remind\] planned: .* $AT" || fail "the app did not plan the reminder"

# the app is left and its process ended, as Android does it (not "force stop": after that no app may do anything until it is opened)
adb shell input keyevent HOME; sleep 6
PID=$(adb shell pidof $PKG | tr -d '\r' || true); [ -z "$PID" ] || adb shell kill -9 "$PID"; sleep 3
adb shell pidof $PKG && fail "the app still runs"
shown && fail "a notification before the time"
for _ in $(seq 60); do shown && break; sleep 5; done
shown || fail "no reminder while the app was closed"
echo "shown at $(now) (chosen: $AT)"
adb shell dumpsys notification --noredact | grep -A25 "NotificationRecord.*pkg=$PKG" | grep -E "android.t(ext|itle)=" || true
adb logcat -d | grep "\[remind\]"
[ "$(now)" = "$AT" ] || fail "the reminder came late"
