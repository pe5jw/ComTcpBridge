# Third-party notices

ComTcpBridge itself is licensed under the MIT License (see [LICENSE](LICENSE)).

This repository does **not** contain, bundle, link against or redistribute any third-party
source code or binaries. The following third-party software is used at runtime or build time
and is obtained separately by the user, under its own license.

## com0com (runtime dependency, not included)

- Purpose: provides the virtual COM port pairs. ComTcpBridge starts the separate program
  `setupc.exe` (part of com0com) as an independent process to create, rename and remove port
  pairs, and opens the resulting ports through the normal Windows device API.
- It is not included in this repository or in builds of ComTcpBridge, and no com0com code is
  copied into or linked with ComTcpBridge.
- com0com is licensed under the GNU General Public License (listed as GPLv2 on its SourceForge
  project page). Its license applies to com0com itself and to anything you obtain from the
  com0com project; see the license files that come with the com0com distribution you install.
- Project page: <https://sourceforge.net/projects/com0com/>
- Homepage: <http://com0com.sourceforge.net/>
- Release 3.0.0.0 files: <https://sourceforge.net/projects/com0com/files/com0com/3.0.0.0/>
- If you redistribute com0com together with ComTcpBridge (for example in an installer), you are
  responsible for complying with com0com's license for that part.

## Microsoft .NET and Windows Forms (build/runtime dependency, not included)

- ComTcpBridge is built with the .NET 8 SDK and runs on the .NET 8 Desktop Runtime (Windows
  Forms). The default build is *framework-dependent*, so the runtime is not part of the output.
- .NET and Windows Forms are open source under the MIT License:
  <https://github.com/dotnet/runtime>, <https://github.com/dotnet/winforms>
- If you publish a self-contained build, the .NET runtime is included in your output and its
  license and third-party notices must accompany your distribution.

## Trademarks

Windows, Task Scheduler, .NET and Windows Forms are trademarks of Microsoft Corporation.
All other product names mentioned are the property of their respective owners.
ComTcpBridge is an independent project and is not affiliated with, endorsed by, or sponsored by
Microsoft or by the com0com project.
