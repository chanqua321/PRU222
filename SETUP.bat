@echo off
set UNITY="C:\Program Files\Unity\Hub\Editor\6000.4.6f1\Editor\Unity.exe"
set PROJECT=d:\KD

echo [1/2] Import packages + GLB models...
%UNITY% -projectPath %PROJECT% -batchmode -quit -logFile %PROJECT%\setup_import.log

echo [2/2] Build Level 1 map...
%UNITY% -projectPath %PROJECT% -executeMethod KimDongBootstrap.RunFullSetup -batchmode -quit -logFile %PROJECT%\setup_build.log

echo Done. Open Unity Hub and load project: %PROJECT%
echo Scene: Assets/Scenes/Level1_Tutorial.unity
pause
