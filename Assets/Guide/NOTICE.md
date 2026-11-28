# Getting started demonstrations

These are recordings of APEX CameraD's actual Russian and English UI using a private fixture camera. No user's camera, personal configuration, clipboard or OBS installation was recorded. Cursor and click markers are added by the recording harness. Effects and background segmentation are produced by the application's renderer and model.

The sample photo shows Eileen Collins, from NASA Great Images, distributed as `astronaut.png` by scikit-image v0.25.2. Upstream describes it as public domain, with no known copyright restrictions.

Source: https://github.com/scikit-image/scikit-image/blob/v0.25.2/skimage/data/astronaut.png

The OBS URL is a redacted example; users must copy their own URL from the running app. The OBS portion demonstrates the CameraD controls; instructions describe adding a Browser Source in OBS.

To regenerate: build the app, run `APEX CameraD.exe --record-guide artifacts/guide-recording-final tests/Fixtures/astronaut.png`, then `scripts/Build-GuideMedia.ps1`. Run from this repository with absolute argument paths. Recording uses isolated smoke settings and an image-only capture helper. MP4 files are H.264/yuv420p with no audio; PNG posters are fallback images. Playback loops only while its guide page is open.
