// WPF's SDK props remove System.IO and System.Net.Http from the implicit using set (to avoid
// colliding with System.Windows.Shapes.Path). The launcher uses IO types unqualified throughout,
// so bring those two namespaces back for every file.
global using System.IO;
global using System.Net.Http;
