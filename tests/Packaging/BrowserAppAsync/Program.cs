// Top-level statements with an asynchronous Main: runs in every browser (and on the desktop).
using WinFormsApp;

ApplicationConfiguration.Initialize();
await Application.RunAsync(new Form1());
