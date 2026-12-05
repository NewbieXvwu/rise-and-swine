#!/usr/bin/env bash
# Executed by reactivecircus/android-emulator-runner after the device boots.
# The action runs each line of its `script` input separately, so the whole
# capture lives in this file instead. The isolation and install steps are the
# ones in tools/retail-save/run-emulator.sh.
set -euxo pipefail

PACKAGE=com.rovio.BadPiggiesHD
# Unity 2017 writes persistentDataPath to external storage in this build.
DATA_DIR=/storage/emulated/0/Android/data/$PACKAGE/files
TARGETS=${RS_LIGHT_TARGETS:-episode_6_level_30 episode_6_level_8 episode_6_level_32 S-D}

mkdir -p work/light

collect() {
	set +e
	for file in $(adb shell "ls $DATA_DIR/retail-light-*.txt 2>/dev/null" | tr -d '\r'); do
		adb exec-out "cat '$file'" > "work/light/$(basename "$file")"
	done
	adb logcat -d > work/logcat-final.txt
	ls -la work/light
}
trap collect EXIT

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

adb logcat -G 16M || true
adb shell input keyevent KEYCODE_WAKEUP || true
adb shell wm dismiss-keyguard || true

failed=0
first=1
for target in $TARGETS; do
	name=${target// /_}
	adb shell am force-stop $PACKAGE
	adb logcat -c || true
	adb shell am start -n $PACKAGE/com.rovio.rcs.RovioUnityActivity --es rs_light_target "$target" || true
	if [ "$first" = 1 ] && adb shell dumpsys window | grep -q GrantPermissionsActivity; then
		adb shell input tap 960 620 || true
	fi
	first=0
	result=timeout
	for i in $(seq 1 360); do
		if adb shell "test -f $DATA_DIR/retail-light-done-$name.txt" >/dev/null 2>&1; then
			result=done
			break
		fi
		if adb shell "test -f $DATA_DIR/retail-light-error-$name.txt" >/dev/null 2>&1; then
			result=error
			break
		fi
		sleep 2
	done
	echo "$target: $result after $i polls" | tee -a work/light/targets.txt
	adb logcat -d > "work/light/logcat-$name.txt" || true
	if [ "$result" != done ]; then
		failed=1
	fi
done
adb shell am force-stop $PACKAGE
exit $failed
