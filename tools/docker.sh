# Wird von den Skripten eingebunden: setzt $DOCKER auf "docker" oder, wenn das ohne
# Rechte nicht geht, auf "sudo docker". Mit DOCKER=… lässt es sich vorgeben.
if [ -z "$DOCKER" ]; then
  if docker info >/dev/null 2>&1; then DOCKER=docker; else DOCKER="sudo docker"; fi
fi
