using apiCrud.DTOs;

namespace apiCrud.Interface
{
    public interface IUserService
    {
        Task<IEnumerable<UserResponseDto>> GetAllAsync();

        Task<UserResponseDto?> GetByIdAsync(int id);

        Task<UserResponseDto> CreateAsync(CreateUserDto createUserDto);

        Task<bool> UpdateAsync(int id, UpdateUserDto updateUserDto);

        Task<bool> DeleteAsync(int id);
    }
}