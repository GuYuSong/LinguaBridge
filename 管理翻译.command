#!/bin/sh
export LINGUABRIDGE_HOME="$HOME/.linguabridge"
bridge=$LINGUABRIDGE_HOME/bin/LinguaBridge
[ -x "$bridge" ] || sh "$(dirname "$0")/install.sh" || exit 1
exec "$bridge" bridge menu
