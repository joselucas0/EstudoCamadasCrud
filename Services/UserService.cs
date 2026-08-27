using apiCrud.DTOs;
using apiCrud.Interface;
using apiCrud.Models;

namespace apiCrud.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _repository;

        public UserService(IUserRepository repository)
        {
            _repository = repository;
        }

        public async Task<IEnumerable<UserResponseDto>> GetAllAsync()
        {
            var users = await _repository.GetAllAsync();

            return users.Select(Map);
        }

        public async Task<UserResponseDto?> GetByIdAsync(int id)
        {
            var user = await _repository.GetByIdAsync(id);

            return user is null ? null : Map(user);
        }

        public async Task<UserResponseDto> CreateAsync(CreateUserDto createUserDto)
        {
            var user = new User
            {
                Name = createUserDto.Name,
                Email = createUserDto.Email,
                Password = createUserDto.Password
            };

            var created = await _repository.AddAsync(user);

            return Map(created);
        }

        public async Task<bool> UpdateAsync(int id, UpdateUserDto updateUserDto)
        {
            var user = await _repository.GetByIdAsync(id);

            if (user is null)
            {
                return false;
            }

            user.Name = updateUserDto.Name;
            user.Email = updateUserDto.Email;
            user.Password = updateUserDto.Password;

            await _repository.UpdateAsync(user);

            return true;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var user = await _repository.GetByIdAsync(id);

            if (user is null)
            {
                return false;
            }

            await _repository.DeleteAsync(user);

            return true;
        }

        private static UserResponseDto Map(User user)
        {
            return new UserResponseDto
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email
            };
        }
    }
}
