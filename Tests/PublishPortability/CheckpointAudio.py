"""Run checkpoint audio and settings regressions against a published package."""
import sys
import Movement

Movement.FLAGS = ("--checkpoint-audio-settings", "--checkpoint-menu-feedback", "--audio-unavailable-flow",
                  "--settings-audio-ui", "--checkpoint-paused-hud-keys")
Movement.SUITE = "checkpoint-audio"

if __name__ == "__main__":
    sys.exit(Movement.main())
