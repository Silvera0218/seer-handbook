using System.Windows;
using System.Windows.Markup;

internal static class HandbookTheme {
    static ResourceDictionary controls;
    internal static void Apply(Window window) {
        window.Language=XmlLanguage.GetLanguage("zh-CN");
        if(controls==null)
            using(var stream=typeof(HandbookTheme).Assembly.GetManifestResourceStream("Controls.xaml"))
                controls=(ResourceDictionary)XamlReader.Load(stream);
        window.Resources.MergedDictionaries.Add(controls);
    }
}
