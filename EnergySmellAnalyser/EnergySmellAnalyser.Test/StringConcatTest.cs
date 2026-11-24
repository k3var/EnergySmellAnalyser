using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = EnergySmellAnalyser.Test.CSharpAnalyzerVerifier<EnergySmellAnalyser.StringConcatLoopAnalyser>;

namespace EnergySmellAnalyser.Test
{
    [TestClass]
    public class StringConcatTest
    {
        // ===== Code that SHOULD be flagged =====
        // {|ESA001:...|} marks the exact spot where a warning must appear.

        [TestMethod]
        public async Task Flags_Concat_In_Foreach()
        {
            var code = @"
class C
{
    string Join(string[] items)
    {
        string result = """";
        foreach (var item in items)
            {|ESA001:result += item|};
        return result;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Concat_In_For()
        {
            var code = @"
class C
{
    string Build()
    {
        string s = """";
        for (int i = 0; i < 10; i++)
            {|ESA001:s += ""x""|};
        return s;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Concat_In_While()
        {
            var code = @"
class C
{
    string Build()
    {
        string s = """";
        int i = 0;
        while (i < 10)
        {
            {|ESA001:s += ""x""|};
            i++;
        }
        return s;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Concat_In_DoWhile()
        {
            var code = @"
class C
{
    string Build()
    {
        string s = """";
        int i = 0;
        do
        {
            {|ESA001:s += ""x""|};
            i++;
        } while (i < 10);
        return s;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Concat_Nested_In_If_Inside_Loop()
        {
            var code = @"
class C
{
    string Build(int[] numbers)
    {
        string s = """";
        foreach (var n in numbers)
        {
            if (n > 0)
                {|ESA001:s += n.ToString()|};
        }
        return s;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        // ===== Code that should NOT be flagged (no markers = no warnings) =====

        [TestMethod]
        public async Task Ignores_StringBuilder_In_Loop()
        {
            var code = @"
using System.Text;
class C
{
    string Join(string[] items)
    {
        var sb = new StringBuilder();
        foreach (var item in items)
            sb.Append(item);
        return sb.ToString();
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_Int_Addition_In_Loop()
        {
            var code = @"
class C
{
    int Sum(int[] numbers)
    {
        int total = 0;
        foreach (var n in numbers)
            total += n;
        return total;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_Concat_Outside_Loop()
        {
            var code = @"
class C
{
    string Greet(string name)
    {
        string message = ""Hello"";
        message += name;
        return message;
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        // Known false positive: the string is created fresh on every pass,
        // so it never grows. Expect this to FAIL until you refine the rule.
        [TestMethod]
        public async Task Ignores_String_Declared_Inside_Loop()
        {
            var code = @"
class C
{
    void Run(string[] items)
    {
        foreach (var item in items)
        {
            string line = """";
            line += item;
        }
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }
    }
}