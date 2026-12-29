# README pictures

These scripts draw every SVG in `docs/assets/readme`. Change a script and run it again, never edit an SVG by hand.

```bash
cd docs/assets/readme-source
python3 hero.py && python3 scenes.py && python3 phone.py && python3 safety.py && python3 panel.py
```

They need Python with pycairo and PyGObject, Pango, ffmpeg, and the fonts Adwaita Sans and JetBrainsMono Nerd Font.

The GitHub and Docker marks come from [Font Awesome Free](https://fontawesome.com/license/free) (CC BY 4.0). The funnel
and the moon follow [Feather Icons](https://github.com/feathericons/feather/blob/main/LICENSE) (MIT).
