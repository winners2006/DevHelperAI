using System.Windows;
using System.Windows.Controls;

namespace DeskGuide;

internal static partial class Ui
{
    // The application has one main window. Modal dialogs inherit its resource dictionary.
    internal static bool IsEnglish {get;private set;}
    internal static void Apply(ResourceDictionary resources,bool english){
        IsEnglish=english;
        foreach(var (key,ru,en) in Labels)resources[key]=english?en:ru;
    }
    internal static string Pick(string ru,string en)=>IsEnglish?en:ru;
}

public partial class MainWindow
{
    RadioButton[] Sections=>[NavDraft,NavLinks,NavProfile,NavCode,NavChat,NavHome];

    void ResizeShell(object sender,SizeChangedEventArgs e){
        if(Sidebar==null || English==null)return;
        bool small=ActualWidth<1010;
        Sidebar.Width=small?82:214;
        BrandName.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        Locales.Rows=small?2:1;
        Russian.Content=small?"RU":"Русский";
        English.Content=small?"EN":"English";
        bool shortWindow=ActualHeight<705;
        Tabs.Margin=new Thickness(small?12:20,shortWindow?9:16,small?12:20,shortWindow?9:16);
        Mascot.Height=shortWindow?76:112;
        Mascot.Width=shortWindow?118:173;
        HomeGoal.Height=shortWindow?70:102;
        Samples.Margin=new Thickness(0,shortWindow?13:28,0,0);
        CodeTask.Height=shortWindow?45:74;
        CodeLang.Margin=shortWindow?new Thickness(0,4,0,5):new Thickness(0,12,0,14);
        CaptureTip.Visibility=shortWindow?Visibility.Collapsed:Visibility.Visible;
        ScopeHint.Margin=shortWindow?new Thickness(0,2,0,4):new Thickness(0,6,0,10);
    }
    void ChooseMode(object sender,RoutedEventArgs e){
        Modes.SelectedIndex=ConnectionOptions.Children.IndexOf((RadioButton)sender);
    }
    void Navigate(object sender,RoutedEventArgs e){
        Tabs.SelectedIndex=int.Parse((string)((RadioButton)sender).CommandParameter);
        if(Tabs.SelectedItem==HomeTab){
            Tabs.UpdateLayout();
            if(Welcome.IsVisible)HomeGoal.Focus();
        }
    }
    void SyncSection(){
        var current=Sections[Tabs.SelectedIndex];
        current.IsChecked=true;
        Section.Text=current.Content as string;
        bool home=Tabs.SelectedItem==HomeTab;
        HomeMode.Visibility=home?Visibility.Visible:Visibility.Collapsed;
        VoiceTools.Visibility=Modes.Visibility=home || Tabs.SelectedIndex==1?Visibility.Collapsed:Visibility.Visible;
    }
    void InitLanguage(){
        Ui.Apply(Resources,options.UiLanguage=="en");
        English.IsChecked=Ui.IsEnglish;
        Russian.IsChecked=!Ui.IsEnglish;
    }
    void LanguageClick(object sender,RoutedEventArgs e){
        if(running!=null || watch!=null){
            English.IsChecked=Ui.IsEnglish;
            Russian.IsChecked=!Ui.IsEnglish;
            Status.Text=Ui.Pick("Остановите текущую операцию, чтобы сменить язык.","Stop the current operation before changing the language.");
            return;
        }
        if((sender==English)==Ui.IsEnglish)return;
        Quiet();
        options.UiLanguage=sender==English?"en":"ru";
        InitLanguage();
        SyncSection();
        if(Targets.ItemsSource!=null){
            var selection=Targets.SelectedItem;
            Targets.Items.Refresh();
            if(selection is LocalSource){
                Targets.SelectedItem=null;
                Targets.SelectedItem=selection;
            }
        }
        if(Modes.SelectedItem is ComboBoxItem mode)ModeLabel.Text=ConnectionName.Text=mode.Content.ToString();
        RefreshCaptions();
        Persist(Ui.Pick("Язык интерфейса изменён.","Interface language changed."));
    }
    void RefreshCaptions(){
        // Refresh only app-generated captions. Never read back input fields, reports or code.
        foreach(var label in new[]{MemoryHint,WatchStatus,ConnectionHelp,KeyInfo,SourceHelp,LiveState,ReviewText,
                    Heading,SourceNote,OutcomeTitle,Tip})
            label.SetCurrentValue(TextBlock.TextProperty,Ui.Caption(label.Text));
        if(!Copy.IsEnabled)Reason.SetCurrentValue(TextBlock.TextProperty,Ui.Caption(Reason.Text));
        foreach(var button in new[]{Run,WatchButton,AcceptFix,AskCode,HistoryButton,Live,Dictate,VoiceCommand,StartGuided})
            if(button.Content is string text)button.SetCurrentValue(ContentControl.ContentProperty,Ui.Caption(text));
        if(IsLoaded)CaptureLabels();
        SelectionUpdated(this,new());
        LanguageHint.Text=Ui.Pick("Код","Code")+(EditorLanguage==Lang.Auto?"":" · "+EditorLanguage.Label());
        if(SourcePanel.Visibility==Visibility.Visible && Targets.Items.Count>0)DescribeTarget();
    }
}
