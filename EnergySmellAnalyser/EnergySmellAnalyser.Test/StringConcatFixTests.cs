using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = EnergySmellAnalyser.Test.CSharpCodeFixVerifier<
    EnergySmellAnalyser.StringConcatLoopAnalyser,
    EnergySmellAnalyser.StringConcatFixProvider>;

namespace EnergySmellAnalyser.Test
{
    [TestClass]
    public class StringConcatFixTests
    {
        [TestMethod]
        public async Task Replaces_Concat_With_StringBuilder_In_Foreach()
        {
            var source = @"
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
            var fixedSource = @"
class C
{
    string Join(string[] items)
    {
        string result = """";
        var resultBuilder = new System.Text.StringBuilder(result);
        foreach (var item in items)
            resultBuilder.Append(item);
        result = resultBuilder.ToString();
        return result;
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, fixedSource);
        }

        [TestMethod]
        public async Task Replaces_Concat_With_StringBuilder_In_For_Block()
        {
            var source = @"
class C
{
    string Build()
    {
        string s = """";
        for (int i = 0; i < 10; i++)
        {
            {|ESA001:s += ""x""|};
        }
        return s;
    }
}";
            var fixedSource = @"
class C
{
    string Build()
    {
        string s = """";
        var sBuilder = new System.Text.StringBuilder(s);
        for (int i = 0; i < 10; i++)
        {
            sBuilder.Append(""x"");
        }

        s = sBuilder.ToString();
        return s;
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, fixedSource);
        }

        // The variable is read inside the loop, so a StringBuilder would change the
        // behaviour. The warning stays, but no fix may be applied.
        [TestMethod]
        public async Task Offers_No_Fix_When_Variable_Is_Read_In_Loop()
        {
            var source = @"
class C
{
    string Build(string[] items)
    {
        string s = """";
        foreach (var item in items)
        {
            {|ESA001:s += item|};
            System.Console.WriteLine(s);
        }
        return s;
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, source);
        }
    }
}