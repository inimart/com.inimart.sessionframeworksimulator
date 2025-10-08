@echo off
echo Installing version bumper pre-push hook...

REM Create hooks directory if it doesn't exist
if not exist ".git\hooks" mkdir ".git\hooks"

REM Create the pre-push hook
(
echo #!/bin/sh
echo # Pre-push hook for version bumping
echo.
echo # Only run if package.json exists
echo if [ -f "package.json" ]; then
echo     echo "Checking version bump..."
echo     python version_bumper_hook.py
echo     exit $?
echo fi
echo.
echo exit 0
) > .git\hooks\pre-push

echo Hook installed successfully!
echo.
echo The version bumper will now run before each push if:
echo - A package.json exists in the repository root
echo - You have Python installed
echo.
pause