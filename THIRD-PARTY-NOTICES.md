# Third-party notices

WinForms-NT contains or uses the following third-party software.

## dotnet/winforms

Large parts of `System.Windows.Forms` (public API, control logic, layout, data binding, resources) and of its tests
come from https://github.com/dotnet/winforms. The `ApplicationConfiguration` source generator
(`src/System.Windows.Forms.Analyzers`, in the package's `analyzers` folder) is derived from its
ApplicationConfigurationGenerator.

> Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses this file to you under the
> MIT license. Copyright (c) .NET Foundation and Contributors.

## Selawik

The Selawik font (`src/System.Windows.Forms/Resources/Fonts`, embedded in System.Windows.Forms) is Copyright 2015,
Microsoft Corporation, with Reserved Font Name Selawik, licensed under the SIL Open Font License, Version 1.1 (see
`src/System.Windows.Forms/Resources/Fonts/Selawik-LICENSE.txt`).

## DejaVu Sans

The DejaVu Sans fonts of the browser samples (`samples/Browser.Fonts`, served with the samples' pages, not part of any
library; the package carries them, with their license, in `buildTransitive/browser/fonts` for the pages built with its
project SDK) are Copyright (c) 2003 by Bitstream, Inc. (Bitstream Vera), with the DejaVu changes in the public domain, under
the Bitstream Vera license (see `samples/Browser.Fonts/DejaVu-LICENSE.txt`).

## Inter

The Inter fonts of the browser Northwind dashboard (`samples/NorthwindDashboard.Browser/fonts`: `Inter-Regular.ttf`,
`Inter-SemiBold.ttf`, `Inter-Bold.ttf`, served with that sample's page and embedded in the desktop, Android and iOS
builds of the same sample, not part of any library) are the static TrueType
files of Inter 4.1 (`extras/ttf` of `Inter-4.1.zip`, https://github.com/rsms/inter/releases/tag/v4.1), unmodified,
Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter), licensed under the SIL Open Font License,
Version 1.1 (also in `samples/NorthwindDashboard.Browser/fonts/Inter-LICENSE.txt`, served next to the fonts):

```text
Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL

-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION AND CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## OxyPlot

The OxyPlot example browser sample (`samples/OxyPlot.Browser`) compiles, unchanged, the sources of OxyPlot
(https://github.com/oxyplot/oxyplot): its core library, `OxyPlot.WindowsForms`, the example library and the Windows
Forms example browser, from the git submodule `samples/OxyPlot.Browser/oxyplot` pinned at commit
`dc188b7b72a0a2d605b52fae45a1de1d6166e1f1`. Nothing of OxyPlot is committed in this repository; its license is in the
submodule (`LICENSE`) and is served with the sample's page (`LICENSE-OxyPlot.txt`). The MIT License:

```
MIT License

Copyright (c) 2014 OxyPlot contributors

Permission is hereby granted, free of charge, to any person obtaining a
copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be included
in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Package dependencies

The tool package IceTeaGroup.WinForms-NT.Runner (`winforms-nt`, docs/RUNNER.md) *includes* what the library package only depends
on, since a .NET tool cannot have dependencies: System.Drawing.Managed, SDL3 and its binding, Microsoft's
cross-platform packages of the Windows Desktop framework (System.Configuration.ConfigurationManager,
System.Resources.Extensions, System.CodeDom... MIT), and type-forwarding facades generated from the type names of
Microsoft's reference assemblies (Microsoft.WindowsDesktop.App.Ref, MIT, not included). Its `NOTICE.md`
(`tools/winforms-nt/NOTICE.md`) lists every part with its license.

Used, not included in the library package: System.Drawing.Managed (`IceTeaGroup.SystemDrawing-NT`, Ice Tea Group, MIT), SDL3 through `ppy.SDL3-CS`
(SDL: zlib license; the binding: MIT), the Microsoft Edge WebView2 SDK (`Microsoft.Web.WebView2`, its own license),
`System.Configuration.ConfigurationManager` and `System.Formats.Nrbf` (.NET, MIT), WebKitGTK on Linux (system library,
LGPL).

