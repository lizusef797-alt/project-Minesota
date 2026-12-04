# Project Minesota

Project Minesota is a first-person narrative game built in Unity. Late one night, Sam sends you an archive clipping about an old survey station. A photo places it at the south end of Miller Road, but the road on today's map ends in a residential neighborhood. Your first lead is on the computer at home. The next one takes you out onto the road.

![The headlights of a station wagon pick out a sign for Pine Bend gas and food on Miller Road at night.](chapter_2/Documentation/Frames/02b-pine-bend-sign.jpg)

## The two chapters

- **The House.** You start at the computer playing *Shift End*. When Sam's message arrives, you can follow the conversation on the desktop or your phone. Explore the house, pull on your coat, and load the station wagon before heading out. [House scene](Assets/SPUTNIK/Scenes/S01_House.unity)
- **Pine Bend.** Tune in to Pine Bend 91.7 FM on the night drive along Miller Road. When the fuel light comes on, pull in at the station and work the pump by hand. Back on the road, watch the tree line. [Gameplay screenshots](chapter_2/Documentation/Playtest.md)

The in-game dialogue and on-screen prompts are in Russian.

## Play in the Unity Editor

1. Install Git LFS and Unity **6000.6.11f1**. The project records its editor version in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt).
2. Clone the project and download its models, textures, and audio.

   ```sh
   git lfs install
   git clone https://github.com/lizusef797-alt/project-Minesota.git
   cd project-Minesota
   git lfs pull
   ```

3. In Unity Hub, add the cloned folder (the one containing `Assets`, `Packages`, and `ProjectSettings`). Open it and let Unity finish importing. In the Project window, open `Assets/SPUTNIK/Scenes/S01_House.unity` and press **Play**.
4. To play **Pine Bend**, close the editor and merge the contents of `chapter_2/Assets/` into the root `Assets/` folder in your local working copy. Keep the folder structure and all `.meta` files so Unity can resolve the scene's references. Reopen the project, open `Assets/SPUTNIK/Scenes/S02_PineBend.unity`, and press **Play**. To use the chapter's restart buttons, add that scene to the active build profile's scene list.

## Art and audio

The Pine Bend chapter includes its Blender source files, a night-drive preview, and credits for its models, radio music, and sound effects. [Blender files](chapter_2/Art) · [Night-drive preview](chapter_2/Media/SPUTNIK_S02_Night_Drive_Preview.mp4) · [Asset credits and chapter notes (Russian)](chapter_2/README.md) · [Radio and sound credits](chapter_2/Documentation/Pine_Bend_FM_Credits.txt)
