#!/usr/bin/env python3
"""
Package Version Bumper - Git Hook Version
Designed to be called from a git pre-push hook
"""

import tkinter as tk
from tkinter import ttk, messagebox
import json
import os
import subprocess
import sys
from pathlib import Path


class VersionBumperHook:
    def __init__(self, root):
        self.root = root
        self.root.title("Version Bump Before Push?")
        self.root.geometry("500x450")
        
        # Variables
        self.current_version = tk.StringVar(value="Loading...")
        self.new_version = tk.StringVar(value="")
        self.bump_type = tk.StringVar(value="patch")
        self.commit_message = tk.StringVar()
        self.should_bump = tk.BooleanVar(value=False)
        
        # Package info
        self.package_path = Path.cwd()
        self.package_data = None
        
        # Load package info
        if not self.load_package_info():
            messagebox.showerror("Error", "No valid package.json found")
            self.root.quit()
            return
        
        # Check for unpushed commits
        self.unpushed_commits = self.get_unpushed_commits()
        
        # Create GUI
        self.create_widgets()
        
        # Update preview
        self.update_preview()
    
    def load_package_info(self):
        """Load current package.json"""
        package_json_path = self.package_path / "package.json"
        
        if not package_json_path.exists():
            return False
        
        try:
            with open(package_json_path, 'r') as f:
                self.package_data = json.load(f)
                version = self.package_data.get('version', 'No version found')
                package_name = self.package_data.get('name', 'Unknown')
                self.current_version.set(f"{version} ({package_name})")
                return True
        except Exception:
            return False
    
    def get_unpushed_commits(self):
        """Get list of unpushed commits"""
        try:
            # Get commits that are ahead of origin
            result = subprocess.run(
                ['git', 'log', '--oneline', '@{u}..HEAD'],
                capture_output=True, text=True, check=True
            )
            return result.stdout.strip().split('\n') if result.stdout.strip() else []
        except:
            return []
    
    def create_widgets(self):
        # Main frame
        main_frame = ttk.Frame(self.root, padding="10")
        main_frame.grid(row=0, column=0, sticky=(tk.W, tk.E, tk.N, tk.S))
        
        # Title
        title = ttk.Label(main_frame, text="Version Bump Before Push?", 
                         font=("TkDefaultFont", 14, "bold"))
        title.grid(row=0, column=0, columnspan=2, pady=(0, 10))
        
        # Show unpushed commits
        if self.unpushed_commits:
            commits_frame = ttk.LabelFrame(main_frame, text=f"Unpushed Commits ({len(self.unpushed_commits)})", padding="5")
            commits_frame.grid(row=1, column=0, columnspan=2, sticky=(tk.W, tk.E), pady=(0, 10))
            
            commits_text = tk.Text(commits_frame, height=4, width=60)
            commits_text.grid(row=0, column=0)
            commits_text.insert(1.0, '\n'.join(self.unpushed_commits[:5]))
            if len(self.unpushed_commits) > 5:
                commits_text.insert(tk.END, f"\n... and {len(self.unpushed_commits) - 5} more")
            commits_text.config(state=tk.DISABLED)
        
        # Current version
        version_frame = ttk.Frame(main_frame)
        version_frame.grid(row=2, column=0, columnspan=2, sticky=(tk.W, tk.E), pady=(0, 10))
        
        ttk.Label(version_frame, text="Current Version:").grid(row=0, column=0, sticky=tk.W)
        ttk.Label(version_frame, textvariable=self.current_version, 
                 font=("TkDefaultFont", 12, "bold")).grid(row=0, column=1, padx=(10, 0))
        
        # Bump option
        bump_check = ttk.Checkbutton(main_frame, text="Bump version before pushing", 
                                    variable=self.should_bump, command=self.toggle_bump_options)
        bump_check.grid(row=3, column=0, columnspan=2, sticky=tk.W, pady=(0, 10))
        
        # Version bump frame (initially disabled)
        self.bump_frame = ttk.LabelFrame(main_frame, text="Version Bump Options", padding="10")
        self.bump_frame.grid(row=4, column=0, columnspan=2, sticky=(tk.W, tk.E), pady=(0, 10))
        
        # Bump type
        ttk.Radiobutton(self.bump_frame, text="MAJOR (x.0.0)", variable=self.bump_type, value="major", 
                       command=self.update_preview).grid(row=0, column=0, sticky=tk.W)
        ttk.Radiobutton(self.bump_frame, text="MINOR (0.x.0)", variable=self.bump_type, value="minor",
                       command=self.update_preview).grid(row=1, column=0, sticky=tk.W)
        ttk.Radiobutton(self.bump_frame, text="PATCH (0.0.x)", variable=self.bump_type, value="patch",
                       command=self.update_preview).grid(row=2, column=0, sticky=tk.W)
        
        # New version preview
        preview_frame = ttk.Frame(self.bump_frame)
        preview_frame.grid(row=3, column=0, sticky=(tk.W, tk.E), pady=(10, 0))
        
        ttk.Label(preview_frame, text="New Version:").grid(row=0, column=0, sticky=tk.W)
        ttk.Label(preview_frame, textvariable=self.new_version, 
                 font=("TkDefaultFont", 12, "bold"), foreground="green").grid(row=0, column=1, padx=(10, 0))
        
        # Commit message
        ttk.Label(self.bump_frame, text="Version Bump Message:").grid(row=4, column=0, sticky=tk.W, pady=(10, 5))
        self.commit_entry = ttk.Entry(self.bump_frame, textvariable=self.commit_message, width=50)
        self.commit_entry.grid(row=5, column=0, sticky=(tk.W, tk.E))
        
        # Set default commit message
        self.update_default_commit_message()
        self.bump_type.trace('w', self.update_default_commit_message)
        
        # Initially disable bump options
        self.toggle_bump_options()
        
        # Buttons
        button_frame = ttk.Frame(main_frame)
        button_frame.grid(row=5, column=0, columnspan=2, sticky=(tk.E), pady=(20, 0))
        
        ttk.Button(button_frame, text="Continue", command=self.process).grid(row=0, column=0, padx=(0, 5))
        ttk.Button(button_frame, text="Cancel Push", command=self.cancel_push).grid(row=0, column=1)
        
        # Configure grid weights
        self.root.columnconfigure(0, weight=1)
        self.root.rowconfigure(0, weight=1)
        main_frame.columnconfigure(0, weight=1)
    
    def toggle_bump_options(self):
        """Enable/disable bump options based on checkbox"""
        state = "normal" if self.should_bump.get() else "disabled"
        for child in self.bump_frame.winfo_children():
            if isinstance(child, (ttk.Radiobutton, ttk.Entry, ttk.Label)):
                child.configure(state=state)
    
    def update_preview(self, *args):
        """Update the preview of the new version"""
        if not self.package_data:
            return
        
        try:
            current = self.package_data.get('version', '0.0.0')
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
        bump = self.bump_type.get()
        if bump == "major":
            self.commit_message.set("chore: major version bump - breaking changes")
        elif bump == "minor":
            self.commit_message.set("chore: minor version bump - new features")
        else:
            self.commit_message.set("chore: patch version bump")
    
    def process(self):
        """Process the user's choice"""
        if self.should_bump.get():
            if self.bump_version():
                # Version bumped successfully, close and let push continue
                sys.exit(0)
            else:
                # Error occurred, don't push
                sys.exit(1)
        else:
            # User chose not to bump, continue with push
            sys.exit(0)
    
    def cancel_push(self):
        """Cancel the push operation"""
        sys.exit(1)
    
    def bump_version(self):
        """Perform the version bump and commit"""
        if not self.commit_message.get():
            messagebox.showerror("Error", "Please enter a version bump message")
            return False
        
        try:
            # Calculate new version
            current = self.package_data.get('version', '0.0.0')
            parts = current.split('.')
            major, minor, patch = map(int, parts)
            
            if self.bump_type.get() == "major":
                new_version = f"{major + 1}.0.0"
            elif self.bump_type.get() == "minor":
                new_version = f"{major}.{minor + 1}.0"
            else:  # patch
                new_version = f"{major}.{minor}.{patch + 1}"
            
            # Update version in data
            self.package_data['version'] = new_version
            
            # Write updated package.json
            package_json_path = self.package_path / "package.json"
            with open(package_json_path, 'w') as f:
                json.dump(self.package_data, f, indent=2)
                f.write('\n')
            
            # Git operations
            subprocess.run(['git', 'add', 'package.json'], check=True)
            
            # Commit
            commit_msg = f"{self.commit_message.get()} ({new_version})"
            subprocess.run(['git', 'commit', '-m', commit_msg], check=True)
            
            messagebox.showinfo("Success", 
                              f"Version bumped from {current} to {new_version}\n"
                              f"Committed successfully. Push will continue.")
            
            return True
            
        except subprocess.CalledProcessError as e:
            messagebox.showerror("Git Error", f"Git operation failed: {str(e)}")
            return False
        except Exception as e:
            messagebox.showerror("Error", f"Failed to bump version: {str(e)}")
            return False


def main():
    # Check if we're in a git repository
    try:
        subprocess.run(['git', 'status'], capture_output=True, check=True)
    except:
        print("Not in a git repository")
        sys.exit(0)
    
    # Check if package.json exists
    if not Path("package.json").exists():
        print("No package.json found, skipping version bump")
        sys.exit(0)
    
    root = tk.Tk()
    app = VersionBumperHook(root)
    root.mainloop()


if __name__ == "__main__":
    main()