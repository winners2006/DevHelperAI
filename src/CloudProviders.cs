namespace DeskGuide;

internal sealed record CloudPreset(string Name,string Address,string Model)
{
    public string Label=>this==Custom?Ui.Pick(Name,"Other provider · manual"):Name;
    internal static readonly CloudPreset Default=new("OpenAI · GPT","https://api.openai.com/v1","gpt-5-mini");
    internal static readonly CloudPreset Custom=new("Другой сервис · вручную","","");
    internal static readonly IReadOnlyList<CloudPreset> All=[
        Default,
        new("Anthropic · Claude","https://api.anthropic.com/v1","claude-haiku-5-5"),
        new("DeepSeek","https://api.deepseek.com","deepseek-flash"),
        new("Google · Gemini","https://generativelanguage.googleapis.com/v1beta/openai","gemini-helium"),
        new("Mistral AI","https://api.mistral.ai/openai/v1","mistral-small-latest"),
        Custom
    ];

    internal static CloudPreset Match(string? address)
    {
        if(string.IsNullOrWhiteSpace(address))return Custom;
        Uri endpoint;
        try {endpoint=Providers.Endpoint(Mode.Cloud,address);}
        catch(ArgumentException){return Custom;}
        return All.FirstOrDefault(p=>p!=Custom && Providers.Endpoint(Mode.Cloud,p.Address)==endpoint)??Custom;
    }
}
