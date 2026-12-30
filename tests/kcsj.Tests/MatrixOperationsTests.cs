using kcsj.Services;

namespace kcsj.Tests;

public class MatrixOperationsTests
{
    [Fact]
    public void Inverse_WorksWithSmallDiagonalValues()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 1e-3, 0 },
            { 0, 2e-3 }
        });

        MatrixOperations inverse = matrix.Inverse();

        Assert.Equal(1e3, inverse[0, 0], 9);
        Assert.Equal(5e2, inverse[1, 1], 9);
        Assert.Equal(0, inverse[0, 1], 12);
        Assert.Equal(0, inverse[1, 0], 12);
    }

    [Fact]
    public void Inverse_ThrowsForSingularMatrix()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 1, 2 },
            { 2, 4 }
        });

        Assert.Throws<InvalidOperationException>(() => matrix.Inverse());
    }

    [Fact]
    public void InverseSymmetricPositiveDefinite_WorksWithSmallScale()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 4e-4, 1e-4 },
            { 1e-4, 3e-4 }
        });

        MatrixOperations inverse = matrix.InverseSymmetricPositiveDefinite();
        MatrixOperations identity = matrix.Multiply(inverse);

        Assert.Equal(1, identity[0, 0], 9);
        Assert.Equal(1, identity[1, 1], 9);
        Assert.Equal(0, identity[0, 1], 9);
        Assert.Equal(0, identity[1, 0], 9);
    }

    [Fact]
    public void SolveSymmetricPositiveDefinite_SolvesEquation()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 4, 1 },
            { 1, 3 }
        });
        MatrixOperations rhs = new(new double[,]
        {
            { 1 },
            { 2 }
        });

        MatrixOperations solution = matrix.SolveSymmetricPositiveDefinite(rhs);
        MatrixOperations product = matrix.Multiply(solution);

        Assert.Equal(rhs[0, 0], product[0, 0], 10);
        Assert.Equal(rhs[1, 0], product[1, 0], 10);
    }

    [Fact]
    public void InverseSymmetricPositiveDefinite_ThrowsForRankDeficientMatrix()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 1, 1 },
            { 1, 1 }
        });

        Assert.Throws<InvalidOperationException>(
            () => matrix.InverseSymmetricPositiveDefinite());
    }
}
