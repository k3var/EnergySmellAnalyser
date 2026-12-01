using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = EnergySmellAnalyser.Test.CSharpAnalyzerVerifier<EnergySmellAnalyser.CountAnyAnalyser>;

namespace EnergySmellAnalyser.Test
{
    [TestClass]
    public class CountAnyTest
    {
        // ===== Code that SHOULD be flagged =====

        [TestMethod]
        public async Task Flags_Count_Greater_Than_Zero()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool Has(IEnumerable<int> items)
    {
        return {|ESA002:items.Count() > 0|};
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Count_Equals_Zero()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool IsEmpty(IEnumerable<int> items)
    {
        return {|ESA002:items.Count() == 0|};
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Count_With_Predicate()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool HasBig(IEnumerable<int> items)
    {
        return {|ESA002:items.Count(i => i > 10) > 0|};
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Flags_Count_On_A_Linq_Query()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool HasBig(List<int> items)
    {
        return {|ESA002:items.Where(i => i > 10).Count() > 0|};
    }
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        // ===== Code that should NOT be flagged =====

        [TestMethod]
        public async Task Ignores_Any()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool Has(IEnumerable<int> items) => items.Any();
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_List_Count_Property()
        {
            var code = @"
using System.Collections.Generic;
class C
{
    bool Has(List<int> items) => items.Count > 0;
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_Count_Method_On_A_List()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool Has(List<int> items) => items.Count() > 0;
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_Count_On_An_Array()
        {
            var code = @"
using System.Linq;
class C
{
    bool Has(int[] items) => items.Count() > 0;
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }

        [TestMethod]
        public async Task Ignores_Count_Compared_To_Other_Numbers()
        {
            var code = @"
using System.Collections.Generic;
using System.Linq;
class C
{
    bool AtLeastFive(IEnumerable<int> items) => items.Count() > 5;
}";
            await VerifyCS.VerifyAnalyzerAsync(code);
        }
    }
}