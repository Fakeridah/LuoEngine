"""Run the settings and UI checks against the published game library."""

import Movement
import sys

Movement.SUITE = "ui"
Movement.COPY_GAME_DATA = True
Movement.FLAGS = ("--settings-remaining-options", "--settings-audio-ui", "--movement-settings-toggle",
                  "--settings-slider-drag", "--settings-bindings-entry", "--screenshot-binding",
                  "--audio-unavailable-flow", "--graphics-settings-smoke", "--catalog-browser-smoke")

if __name__ == "__main__":
    sys.exit(Movement.main())
