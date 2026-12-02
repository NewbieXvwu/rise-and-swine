#!/usr/bin/env bash
# Executed by reactivecircus/android-emulator-runner after the device boots.
# The action runs each line of its `script` input separately, so the whole
# capture lives in this file instead.
set -euxo pipefail

PACKAGE=com.rovio.BadPiggiesHD
DATA_DIR=/data/data/$PACKAGE
# Unity 2017 writes persistentDataPath to external storage in this build.
SAVE_DIR=/storage/emulated/0/Android/data/$PACKAGE/files
DONE_FILE=$SAVE_DIR/retail-save-done.txt
ERROR_FILE=$SAVE_DIR/retail-save-error.txt

mkdir -p work

capture() {
	set +e
	adb shell "find $DATA_DIR $SAVE_DIR -type f" > work/file-list.txt
	rm -rf work/retail-saves
	mkdir -p work/retail-saves/external work/retail-saves/internal
	adb exec-out "tar -cf - -C $SAVE_DIR ." > work/retail-saves-external.tar
	tar -xf work/retail-saves-external.tar -C work/retail-saves/external
	adb exec-out "tar -cf - -C $DATA_DIR files shared_prefs" > work/retail-saves-internal.tar
	tar -xf work/retail-saves-internal.tar -C work/retail-saves/internal
	adb logcat -d > work/logcat.txt
	find work/retail-saves -type f -print0 | sort -z | xargs -0 sha256sum > work/save-sha256.txt
	cat work/save-sha256.txt
}
trap capture EXIT

adb root || true
adb wait-for-device
adb shell id | tee work/root.txt
adb shell getprop ro.product.cpu.abilist | tee work/abi-list.txt
adb shell getprop ro.dalvik.vm.native.bridge | tee work/native-bridge.txt

adb shell settings put global airplane_mode_on 1
adb shell am broadcast -a android.intent.action.AIRPLANE_MODE --ez state true || true
adb shell svc wifi disable || true
adb shell svc data disable || true
adb shell setprop net.dns1 127.0.0.1 || true
adb shell setprop net.dns2 127.0.0.1 || true
adb shell "iptables -P OUTPUT ACCEPT; iptables -A OUTPUT ! -o lo -j DROP; ip6tables -P OUTPUT ACCEPT; ip6tables -A OUTPUT ! -o lo -j DROP"

verify_drop_rule() {
	local command=$1
	adb shell "$command -C OUTPUT ! -o lo -j DROP"
}

{
	echo "ABI list: $(cat work/abi-list.txt)"
	echo "Native bridge: $(cat work/native-bridge.txt)"
	echo "airplane_mode_on: $(adb shell settings get global airplane_mode_on)"
	echo "Wi-Fi: $(adb shell settings get global wifi_on)"
	adb shell iptables -S OUTPUT
	adb shell ip6tables -S OUTPUT
} | tee work/network-isolation.txt
if ! verify_drop_rule iptables; then
	echo "IPv4 non-loopback DROP rule is not active" | tee -a work/network-isolation.txt
	exit 1
fi
if ! verify_drop_rule ip6tables; then
	echo "IPv6 non-loopback DROP rule is not active" | tee -a work/network-isolation.txt
	exit 1
fi
echo "IPv4 and IPv6 non-loopback DROP rules are active." | tee -a work/network-isolation.txt
if adb shell ping -c 1 -W 2 8.8.8.8 >/dev/null 2>&1; then
	echo "External IPv4 ping unexpectedly succeeded" | tee -a work/network-isolation.txt
	exit 1
fi
echo "External IPv4 ping failed (expected)." | tee -a work/network-isolation.txt
if adb shell ping6 -c 1 -W 2 2001:4860:4860::8888 >/dev/null 2>&1; then
	echo "External IPv6 ping unexpectedly succeeded" | tee -a work/network-isolation.txt
	exit 1
fi
echo "External IPv6 ping failed (expected)." | tee -a work/network-isolation.txt

adb install -r -d --abi armeabi-v7a work/retail-patched-debug.apk | tee work/install.txt \
	|| adb install -r -d work/retail-patched-debug.apk | tee -a work/install.txt
adb shell dumpsys package $PACKAGE | grep -E 'primaryCpuAbi|versionName' | tee -a work/install.txt || true
adb shell pm grant $PACKAGE android.permission.READ_EXTERNAL_STORAGE || true
adb shell pm grant $PACKAGE android.permission.WRITE_EXTERNAL_STORAGE || true
adb shell pm grant $PACKAGE android.permission.READ_PHONE_STATE || true
# The retail launch asks for phone state on first run. If a permission dialog
# still wins the race, dismiss it by accepting the only permission prompt.
if adb shell dumpsys window | grep -q GrantPermissionsActivity; then
	adb shell input tap 960 620 || true
fi

adb shell input keyevent KEYCODE_WAKEUP || true
adb shell wm dismiss-keyguard || true
adb shell am force-stop $PACKAGE
adb logcat -c
adb shell am start -n $PACKAGE/com.rovio.rcs.RovioUnityActivity || true

for i in $(seq 1 300); do
	if adb shell "test -f $DONE_FILE" >/dev/null 2>&1; then
		echo "probe finished after $i polls"
		break
	fi
	if adb shell "test -f $ERROR_FILE" >/dev/null 2>&1; then
		echo "probe reported an error"
		break
	fi
	sleep 2
done

if ! adb shell "test -f $DONE_FILE" >/dev/null 2>&1; then
	echo "Retail save probe did not finish" >&2
	exit 1
fi
