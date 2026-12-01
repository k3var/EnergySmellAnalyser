using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = EnergySmellAnalyser.Test.CSharpCodeFixVerifier<
    EnergySmellAnalyser.CountAnyAnalyser,
    EnergySmellAnalyser.CountAnyFixProvider>;

namespace EnergySmellAnalyser.Test
{
    [TestClass]
    public class CountAnyFixTests
    {
        [TestMethod]
        public async Task Replaces_Count_Greater_Than_Zero_With_Any()
        {
            var source = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool Has(IEnumerable<int> items)
    {
        return {|ESA002:items.Count() > 0|};
    }
}";
            var fixedSource = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool Has(IEnumerable<int> items)
    {
        return items.Any();
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, fixedSource);
        }

        [TestMethod]
        public async Task Replaces_Count_Equals_Zero_With_Not_Any()
        {
            var source = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool IsEmpty(IEnumerable<int> items)
    {
        return {|ESA002:items.Count() == 0|};
    }
}";
            var fixedSource = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool IsEmpty(IEnumerable<int> items)
    {
        return !items.Any();
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, fixedSource);
        }

        [TestMethod]
        public async Task Keeps_The_Predicate()
        {
            var source = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool HasBig(IEnumerable<int> items)
    {
        return {|ESA002:items.Count(i => i > 10) > 0|};
    }
}";
            var fixedSource = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool HasBig(IEnumerable<int> items)
    {
        return items.Any(i => i > 10);
    }
}";
            await VerifyCS.VerifyCodeFixAsync(source, fixedSource);
        }
    }
}