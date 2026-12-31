#!/bin/sh
export LINGUABRIDGE_HOME="$HOME/.linguabridge"
bridge=$LINGUABRIDGE_HOME/bin/LinguaBridge
[ -x "$bridge" ] || sh "$(dirname "$0")/install.sh" || exit 1
"$bridge" bridge t3 launch >/dev/null && echo '翻译服务已启动，正在打开 T3 Code。'
