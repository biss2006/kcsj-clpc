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

    [Fact]
    public void InverseSymmetricPositiveDefinite_IsSymmetricForLargerMatrix()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 10, 2, 1, 0 },
            { 2, 8, 3, 1 },
            { 1, 3, 9, 2 },
            { 0, 1, 2, 7 }
        });

        MatrixOperations inverse = matrix.InverseSymmetricPositiveDefinite();
        MatrixOperations identity = matrix.Multiply(inverse);

        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                Assert.Equal(i == j ? 1.0 : 0.0, identity[i, j], 9);
                Assert.Equal(inverse[i, j], inverse[j, i], 12);
            }
        }
    }

    [Fact]
    public void SolveSymmetricPositiveDefinite_SolvesMultipleRightHandSides()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 5, 1, 0 },
            { 1, 4, 1 },
            { 0, 1, 3 }
        });
        MatrixOperations rhs = new(new double[,]
        {
            { 1, 2 },
            { 3, 1 },
            { 2, 4 }
        });

        MatrixOperations solution = matrix.SolveSymmetricPositiveDefinite(rhs);
        MatrixOperations product = matrix.Multiply(solution);

        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                Assert.Equal(rhs[i, j], product[i, j], 10);
            }
        }
    }

    [Fact]
    public void InverseSymmetricPositiveDefinite_ThrowsForAsymmetricMatrix()
    {
        MatrixOperations matrix = new(new double[,]
        {
            { 4, 1 },
            { 2, 3 }
        });

        Assert.Throws<InvalidOperationException>(
            () => matrix.InverseSymmetricPositiveDefinite());
    }
}
