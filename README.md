# Level Maker

![BITE gameplay](LINK_TO_GIF)

When I was designing the levels, I realized how tedious it would be to build them by hand, one by one. It meant dragging the wall prefabs into the scene and adjusting their position, rotation, collider, sprite renderer, and so on. And if I later wanted to modify any wall, I had to repeat the whole process. On top of that, building them by hand made it very hard to standardize measurements across all the levels.

That is why I created a small tool that lets me create and delete walls inside a grid with just a few clicks. That is how this tool was born, and thanks to it I saved countless hours of work, building levels from scratch and iterating on them based on playtesting feedback.

![Creating levels in the Scene View](LINK_TO_GIF)

## Features

These are its main features:

- **Editor window:** the properties are displayed in a clear and organized way. It also includes two buttons and a legend with all the keyboard shortcuts.

  ![Level Maker window](LINK_TO_IMAGE)

- **Drawing mode:** walls are drawn by simply selecting the wall type and clicking on two points of the grid (except for StickyWall, which is drawn with a single point). Walls can also be deleted by holding Shift and clicking on them.

- **Shortcuts:** the tool has several shortcuts that make the creation process easier, without having to click on the editor window. They are described in the legend of the window.

  ![Shortcuts legend](LINK_TO_IMAGE)

- **Persistent data:** the wall prefabs and the wall parent name are kept between scenes, sessions and devices. They are saved in `ProjectSettings/LevelMakerSettings.json`, which allows them to be updated through version control. The rest of the settings are also kept between scenes and sessions.

  ![Window with all the sections expanded](LINK_TO_IMAGE)

- **Full Undo/Redo:** both the creation and the deletion of walls can be undone and redone, which also makes the workflow much smoother and ties in well with Unity.

## DEMO

The repository only contains the code of the tool. I have also included a Unity Package with a demo where you can try it: [Download Unity Package](LINK_TO_UNITYPACKAGE)

This demo is a reduced version of BITE, adapted so the Level Maker can be tried out.

The demo is built with Unity 2022.3.62f3, the Built-In Render Pipeline and Unity's Input System package.

## AI Disclaimer

I used AI assistance in this repository for:

- The code comments, which were written with AI assistance.
- A final cleanup pass over the code (formatting consistency and dead code removal).
- Fixing potential weaknesses of the tool and adding usability improvements for people outside the project.
- Fixing a wall bounce bug in the demo code.
