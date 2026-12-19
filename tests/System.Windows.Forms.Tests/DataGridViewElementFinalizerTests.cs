// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The WinForms-NT counterpart of the upstream DataGridViewElement_Subclasses_SuppressFinalizeCall test, whose closed
///  list of types does not know the modern DataGridView columns that are in this assembly too: every band and cell type
///  of the assembly skips its (empty) finalizer, and the subclasses of applications keep theirs.
/// </summary>
public class DataGridViewElementFinalizerTests
{
    public static TheoryData<Type> AssemblyTypes()
    {
        TheoryData<Type> data = [];
        foreach (Type type in typeof(DataGridViewElement).Assembly.GetTypes())
        {
            if (type == typeof(DataGridViewBand) || type == typeof(DataGridViewCell)
                || type.IsSubclassOf(typeof(DataGridViewBand)) || type.IsSubclassOf(typeof(DataGridViewCell)))
            {
                data.Add(type);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AssemblyTypes))]
    public void BandAndCellTypes_SkipTheFinalizer(Type type)
        => Assert.True(
            DataGridViewElement.FinalizerIsEmpty(type),
            $"{type} is not in DataGridViewElement.s_emptyFinalizers: add it when its Dispose(false) releases nothing.");

    [Fact]
    public void ModernTypes_AreChecked()
    {
        List<Type> types = [.. typeof(DataGridViewElement).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(DataGridViewElement)))];
        Assert.Contains(typeof(DataGridViewChipColumn), types);
        Assert.Contains(typeof(DataGridViewSparklineCell), types);
        Assert.Contains(typeof(DataGridViewTextBoxCell), types);
    }

    [Fact]
    public void ApplicationSubclasses_KeepTheirFinalizer()
    {
        Assert.False(DataGridViewElement.FinalizerIsEmpty(typeof(ApplicationCell)));
        Assert.False(DataGridViewElement.FinalizerIsEmpty(typeof(ApplicationColumn)));
    }

    private sealed class ApplicationCell : DataGridViewTextBoxCell
    {
    }

    private sealed class ApplicationColumn : DataGridViewColumn
    {
    }
}
