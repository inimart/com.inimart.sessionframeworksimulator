#!/usr/bin/env python3
"""
Package Version Bumper
A generic tool to bump version numbers in package.json files following semantic versioning.
"""

import tkinter as tk
from tkinter import ttk, filedialog, messagebox
import json
import os
import subprocess
from pathlib import Path


class VersionBumper:
    def __init__(self, root):
        self.root = root
        self.root.title("Package Version Bumper")
        self.root.geometry("500x400")
        
        # Variables
        self.package_path = tk.StringVar()
        self.current_version = tk.StringVar(value="No package selected")
        self.new_version = tk.StringVar(value="")
        self.bump_type = tk.StringVar(value="patch")
        self.commit_message = tk.StringVar()
        
        # Auto-detect package.json in current directory
        self.auto_detect_package()
        
        # Create GUI
        self.create_widgets()
        
        # Update version display if package was auto-detected
        if self.package_path.get():
            self.load_package_version()
    
    def auto_detect_package(self):
        """Check if there's a package.json in the current directory"""
        current_dir = Path.cwd()
        package_json = current_dir / "package.json"
        if package_json.exists():
            self.package_path.set(str(current_dir))
    
    def create_widgets(self):
        # Main frame
        main_frame = ttk.Frame(self.root, padding="10")
        main_frame.grid(row=0, column=0, sticky=(tk.W, tk.E, tk.N, tk.S))
        
        # Package selection
        ttk.Label(main_frame, text="Package Directory:").grid(row=0, column=0, sticky=tk.W, pady=(0, 5))
        
        path_frame = ttk.Frame(main_frame)
        path_frame.grid(row=1, column=0, sticky=(tk.W, tk.E), pady=(0, 10))
        
        ttk.Entry(path_frame, textvariable=self.package_path, width=50).grid(row=0, column=0, padx=(0, 5))
        ttk.Button(path_frame, text="Browse", command=self.browse_package).grid(row=0, column=1)
        
        # Current version display
        version_frame = ttk.Frame(main_frame)
        version_frame.grid(row=2, column=0, sticky=(tk.W, tk.E), pady=(0, 10))
        
        ttk.Label(version_frame, text="Current Version:").grid(row=0, column=0, sticky=tk.W)
        ttk.Label(version_frame, textvariable=self.current_version, font=("TkDefaultFont", 12, "bold")).grid(row=0, column=1, padx=(10, 0))
        
        # Version bump type
        bump_frame = ttk.LabelFrame(main_frame, text="Version Bump Type", padding="10")
        bump_frame.grid(row=3, column=0, sticky=(tk.W, tk.E), pady=(0, 10))
        
        ttk.Radiobutton(bump_frame, text="MAJOR (x.0.0)", variable=self.bump_type, value="major", 
                       command=self.update_preview).grid(row=0, column=0, sticky=tk.W)
        ttk.Radiobutton(bump_frame, text="MINOR (0.x.0)", variable=self.bump_type, value="minor",
                       command=self.update_preview).grid(row=1, column=0, sticky=tk.W)
        ttk.Radiobutton(bump_frame, text="PATCH (0.0.x)", variable=self.bump_type, value="patch",
                       command=self.update_preview).grid(row=2, column=0, sticky=tk.W)
        
        # New version preview
        preview_frame = ttk.Frame(main_frame)
        preview_frame.grid(row=4, column=0, sticky=(tk.W, tk.E), pady=(0, 10))
        
        ttk.Label(preview_frame, text="New Version:").grid(row=0, column=0, sticky=tk.W)
        ttk.Label(preview_frame, textvariable=self.new_version, font=("TkDefaultFont", 12, "bold"), 
                 foreground="green").grid(row=0, column=1, padx=(10, 0))
        
        # Commit message
        ttk.Label(main_frame, text="Commit Message:").grid(row=5, column=0, sticky=tk.W, pady=(0, 5))
        commit_entry = ttk.Entry(main_frame, textvariable=self.commit_message, width=60)
        commit_entry.grid(row=6, column=0, sticky=(tk.W, tk.E), pady=(0, 20))
        
        # Set default commit message
        self.bump_type.trace('w', self.update_default_commit_message)
        
        # Buttons
        button_frame = ttk.Frame(main_frame)
        button_frame.grid(row=7, column=0, sticky=(tk.E))
        
        ttk.Button(button_frame, text="Bump Version", command=self.bump_version).grid(row=0, column=0, padx=(0, 5))
        ttk.Button(button_frame, text="Cancel", command=self.root.quit).grid(row=0, column=1)
        
        # Configure grid weights
        self.root.columnconfigure(0, weight=1)
        self.root.rowconfigure(0, weight=1)
        main_frame.columnconfigure(0, weight=1)
    
    def browse_package(self):
        """Open file dialog to select package directory"""
        directory = filedialog.askdirectory(title="Select Package Directory")
        if directory:
            self.package_path.set(directory)
            self.load_package_version()
    
    def load_package_version(self):
        """Load current version from package.json"""
        if not self.package_path.get():
            return
        
        package_json_path = Path(self.package_path.get()) / "package.json"
        
        if not package_json_path.exists():
            self.current_version.set("No package.json found")
            self.new_version.set("")
            return
        
        try:
            with open(package_json_path, 'r') as f:
                data = json.load(f)
                version = data.get('version', 'No version found')
                package_name = data.get('name', 'Unknown')
                self.current_version.set(f"{version} ({package_name})")
                self.update_preview()
        except Exception as e:
            self.current_version.set(f"Error: {str(e)}")
            self.new_version.set("")
    
    def update_preview(self, *args):
        """Update the preview of the new version"""
        if not self.package_path.get():
            return
        
        package_json_path = Path(self.package_path.get()) / "package.json"
        
        if not package_json_path.exists():
            return
        
        try:
            with open(package_json_path, 'r') as f:
                data = json.load(f)
                current = data.get('version', '0.0.0')
                
            # Parse current version
            parts = current.split('.')
            if len(parts) != 3:
                self.new_version.set("Invalid version format")
                return
            
            major, minor, patch = map(int, parts)
            
            # Calculate new version
            if self.bump_type.get() == "major":
                new = f"{major + 1}.0.0"
            elif self.bump_type.get() == "minor":
                new = f"{major}.{minor + 1}.0"
            else:  # patch
                new = f"{major}.{minor}.{patch + 1}"
            
            self.new_version.set(f"{current} → {new}")
            
        except Exception as e:
            self.new_version.set(f"Error: {str(e)}")
    
    def update_default_commit_message(self, *args):
        """Update default commit message based on bump type"""
        if not self.commit_message.get():  # Only update if empty
            bump = self.bump_type.get()
            if bump == "major":
                self.commit_message.set("Major version bump - Breaking changes")
            elif bump == "minor":
                self.commit_message.set("Minor version bump - New features")
            else:
                self.commit_message.set("Patch version bump - Bug fixes")
    
    def bump_version(self):
        """Perform the version bump, commit, and push"""
        if not self.package_path.get():
            messagebox.showerror("Error", "Please select a package directory")
            return
        
        package_json_path = Path(self.package_path.get()) / "package.json"
        
        if not package_json_path.exists():
            messagebox.showerror("Error", "No package.json found in selected directory")
            return
        
        if not self.commit_message.get():
            messagebox.showerror("Error", "Please enter a commit message")
            return
        
        try:
            # Read current package.json
            with open(package_json_path, 'r') as f:
                data = json.load(f)
            
            current_version = data.get('version', '0.0.0')
            parts = current_version.split('.')
            if len(parts) != 3:
                messagebox.showerror("Error", "Invalid version format in package.json")
                return
            
            major, minor, patch = map(int, parts)
            
            # Calculate new version
            if self.bump_type.get() == "major":
                new_version = f"{major + 1}.0.0"
            elif self.bump_type.get() == "minor":
                new_version = f"{major}.{minor + 1}.0"
            else:  # patch
                new_version = f"{major}.{minor}.{patch + 1}"
            
            # Update version in data
            data['version'] = new_version
            
            # Write updated package.json
            with open(package_json_path, 'w') as f:
                json.dump(data, f, indent=2)
                f.write('\n')  # Add newline at end of file
            
            # Git operations
            os.chdir(self.package_path.get())
            
            # Check git status
            result = subprocess.run(['git', 'status', '--porcelain'], capture_output=True, text=True)
            if result.returncode != 0:
                messagebox.showerror("Error", "Not a git repository")
                return
            
            # Add package.json
            subprocess.run(['git', 'add', 'package.json'], check=True)
            
            # Commit
            commit_msg = f"{self.commit_message.get()} - v{new_version}"
            subprocess.run(['git', 'commit', '-m', commit_msg], check=True)
            
            # Push
            result = subprocess.run(['git', 'push'], capture_output=True, text=True)
            if result.returncode != 0:
                messagebox.showerror("Error", f"Failed to push: {result.stderr}")
                return
            
            messagebox.showinfo("Success", 
                              f"Version bumped from {current_version} to {new_version}\n"
                              f"Committed and pushed successfully!")
            
            # Reload version display
            self.load_package_version()
            self.commit_message.set("")
            
        except subprocess.CalledProcessError as e:
            messagebox.showerror("Git Error", f"Git operation failed: {str(e)}")
        except Exception as e:
            messagebox.showerror("Error", f"Failed to bump version: {str(e)}")


def main():
    root = tk.Tk()
    app = VersionBumper(root)
    root.mainloop()


if __name__ == "__main__":
    main()