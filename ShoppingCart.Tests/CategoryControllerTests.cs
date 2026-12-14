using Moq;
using System.Linq.Expressions;
using ShoppingCart.DataAccess.Repositories;
using ShoppingCart.DataAccess.ViewModels;
using ShoppingCart.Models;
using ShoppingCart.Tests.Datasets;
using ShoppingCart.Web.Areas.Admin.Controllers;
using Xunit;

namespace ShoppingCart.Tests;

public class CategoryControllerTests
{
    private readonly Mock<ICategoryRepository> _categories = new();
    private readonly Mock<IUnitOfWork> _unit = new();
    private readonly CategoryController _controller;

    public CategoryControllerTests()
    {
        _unit.SetupGet(u => u.Category).Returns(_categories.Object);
        _controller = new CategoryController(_unit.Object);
    }

    [Fact]
    public void GetCategories_All_ReturnAllCategories()
    {
        _categories.Setup(r => r.GetAll(null)).Returns(CategoryDataset.Categories);

        var result = _controller.Get();

        Assert.Equal(CategoryDataset.Categories, result.Categories);
        _categories.Verify(r => r.GetAll(null), Times.Once);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void Get_EmptyRepository_ReturnsEmptyList()
    {
        _categories.Setup(r => r.GetAll(null)).Returns(Array.Empty<Category>());

        var result = _controller.Get();

        Assert.Empty(result.Categories);
        _categories.Verify(r => r.GetAll(null), Times.Once);
    }

    [Fact]
    public void Get_ExistingId_ReturnsMatchingCategory()
    {
        var target = new Category { Id = 7, Name = "Клавіатури" };
        GivenCategories(new Category { Id = 1, Name = "Кабелі" }, target);

        var result = _controller.Get(7);

        Assert.Same(target, result.Category);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void Get_UnknownId_ReturnsNullCategory()
    {
        GivenCategories(new Category { Id = 1, Name = "Кабелі" });

        var result = _controller.Get(99);

        Assert.Null(result.Category);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void CreateUpdate_ZeroId_AddsAndSaves()
    {
        var category = new Category { Id = 0, Name = "Монітори" };

        _controller.CreateUpdate(new CategoryVM { Category = category });

        _categories.Verify(r => r.Add(category), Times.Once);
        _categories.VerifyNoOtherCalls();
        _unit.Verify(u => u.Save(), Times.Once);
    }

    [Fact]
    public void CreateUpdate_ExistingId_UpdatesAndSaves()
    {
        var category = new Category { Id = 1, Name = "Кабелі та перехідники" };

        _controller.CreateUpdate(new CategoryVM { Category = category });

        _categories.Verify(r => r.Update(category), Times.Once);
        _categories.VerifyNoOtherCalls();
        _unit.Verify(u => u.Save(), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void CreateUpdate_InvalidModel_RejectsWrite(int id)
    {
        var model = new CategoryVM { Category = new Category { Id = id, Name = "" } };
        // MVC normally fills ModelState before invoking the action.
        _controller.ModelState.AddModelError("Category.Name", "Вкажіть назву");

        var error = Assert.Throws<Exception>(() => _controller.CreateUpdate(model));

        Assert.Equal("Model is invalid", error.Message);
        _categories.VerifyNoOtherCalls();
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void CreateUpdate_AddFails_DoesNotSave()
    {
        var model = new CategoryVM { Category = new Category { Name = "Принтери" } };
        var failure = new InvalidOperationException("Add failed");
        _categories.Setup(r => r.Add(model.Category)).Throws(failure);

        var error = Assert.Throws<InvalidOperationException>(() => _controller.CreateUpdate(model));

        Assert.Same(failure, error);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void DeleteData_ExistingId_DeletesOnlyMatchingCategory()
    {
        var target = new Category { Id = 7, Name = "Клавіатури" };
        GivenCategories(new Category { Id = 1, Name = "Кабелі" }, target);

        _controller.DeleteData(7);

        _categories.Verify(r => r.Delete(target), Times.Once);
        _categories.Verify(r => r.Delete(It.IsAny<Category>()), Times.Once);
        _unit.Verify(u => u.Save(), Times.Once);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(null)]
    public void DeleteData_NoMatch_LeavesRepositoryUnchanged(int? id)
    {
        GivenCategories(new Category { Id = 1, Name = "Кабелі" });

        var error = Assert.Throws<Exception>(() => _controller.DeleteData(id));

        Assert.Equal("Category not found", error.Message);
        _categories.Verify(r => r.Delete(It.IsAny<Category>()), Times.Never);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    private void GivenCategories(params Category[] rows)
    {
        // Execute the controller's filter rather than returning the target unconditionally.
        _categories.Setup(r => r.GetT(It.IsAny<Expression<Func<Category, bool>>>(), null))
            .Returns((Expression<Func<Category, bool>> filter, string? _) =>
                rows.FirstOrDefault(filter.Compile())!);
    }
}
