namespace Compiler;

class ILStringResourcesPass : ICompilerPass
{
    public void Execute(CompilerContext context)
    {
        // Every static field and fixed static array has its place by now.
        if (context.StaticDataSize > 0)
            context.GlobalOutputFile.WriteLine($"StaticDataSize = {context.StaticDataSize}");

        foreach (var stringResource in context.StringValues)
        {
            if (context.OptimizedStringValues.Contains(stringResource.Value))
                continue;
            string outputLine = $"string_{stringResource.Key} .text {TassText(stringResource.Value)},0";
            context.GlobalOutputFile.WriteLine(outputLine);
        }

        foreach (var initValue in context.InitValues)
        {
            var label = context.GetInitValueLabel(initValue);
            context.GlobalOutputFile.WriteLine($"{label} .byte {initValue}");
        }

        // One routine per constant divisor in use (OpDivConst); skip = the
        // leading dividend bits that can never reach the divisor.
        foreach (var (width, divisor) in context.DivConstRoutines)
        {
            int skip = 0;
            while ((2 << skip) <= divisor)
                skip++;
            context.GlobalOutputFile.WriteLine($"DivConst{width}_{divisor}");
            context.GlobalOutputFile.WriteLine($"    #div_const{width}_body {divisor}, {skip}");
        }

    }

    // A C# string as 64tass .text operands: quoted, a quote doubled, and a
    // control character (which cannot stand in an asm line) as its number
    // (a"b and a newline -> "a""b",10). "" for the empty string.
    public static string TassText(string value)
    {
        var parts = new System.Collections.Generic.List<string>();
        var run = new System.Text.StringBuilder();
        foreach (char c in value)
        {
            if (c >= ' ')
            {
                run.Append(c == '"' ? "\"\"" : c.ToString());
                continue;
            }
            if (run.Length > 0)
                parts.Add($"\"{run}\"");
            run.Clear();
            parts.Add(((int)c).ToString());
        }
        if (run.Length > 0 || parts.Count == 0)
            parts.Add($"\"{run}\"");
        return string.Join(",", parts);
    }
}