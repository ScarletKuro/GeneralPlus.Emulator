// SPDX-License-Identifier: Apache-2.0
// Installs an extension archive as Ghidra's "Install Extensions" window does. Used by scripts/publish-ghidra.ps1.
//@category GeneralPlus

import java.io.File;

import ghidra.app.script.GhidraScript;
import ghidra.util.extensions.ExtensionDetails;
import ghidra.util.extensions.ExtensionUtils;

public class InstallExtension extends GhidraScript {
    @Override
    public void run() throws Exception {
        File archive = new File(getScriptArgs()[0]);
        // The window lists these first, and installing adds to that list.
        ExtensionUtils.getAllInstalledExtensions();
        ExtensionDetails extension = ExtensionUtils.getExtension(archive, true);
        if (extension != null && ExtensionUtils.install(extension, archive, monitor)) {
            println("INSTALLED " + extension.getName() + " for Ghidra " + extension.getVersion());
        }
    }
}
