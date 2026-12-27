#include <forge/abi/forge_abi.h>
#include <algorithm>
#include <array>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {
constexpr std::size_t entity_count=1024, frames=100, trials=5;
constexpr char sprite[]="Assets/Sprites/art.png";
void require(bool ok) { if(!ok) throw std::runtime_error("Snapshot ABI operation failed."); }

/// Compare identical scene and authoritative outputs using the old API and the batched API.
void measure(ForgeEngineHandle engine,bool mixed)
{
    ForgeWorldConfig config{sizeof(config),FORGE_WORLD_KIND_2D,1.0/60.0,4,1,0};
    ForgeWorldHandle world{};
    require(Forge_CreateWorld(engine,&config,&world)==FORGE_OK);
    std::vector<ForgeEntityHandle> ids(entity_count);
    for(std::size_t i=0;i<ids.size();++i)
    {
        require(Forge_CreateEntity(engine,world,nullptr,&ids[i])==FORGE_OK);
        ForgeTransform2D pose{sizeof(pose),static_cast<double>(i%64),static_cast<double>(i/64),0,1,1};
        require(Forge_SetEntityTransform2D(engine,world,ids[i],&pose)==FORGE_OK);
        if(!mixed||i%2==0)require(Forge_SetEntitySprite2D(engine,world,ids[i],sprite,sizeof(sprite)-1)==FORGE_OK);
    }
    std::array<ForgeSnapshot2D,FORGE_SNAPSHOT2D_MAX_BATCH> rows{};
    std::array<char,FORGE_SNAPSHOT2D_PATH_CAPACITY> path{};
    auto legacy=[&] {
        std::uint64_t checksum=0;
        for(auto id:ids)
        {
            ForgeTransform2D pose{};pose.struct_size=sizeof(pose);
            std::uint32_t length{};
            require(Forge_GetEntityTransform2D(engine,world,id,&pose)==FORGE_OK);
            auto result=Forge_GetEntitySprite2D(engine,world,id,path.data(),path.size(),&length);
            require(result==FORGE_OK||result==FORGE_NOT_FOUND);
            checksum+=static_cast<std::uint64_t>(pose.position_x+pose.position_y)+length+
                (length?static_cast<unsigned char>(path[length-1]):0);
        }
        return checksum;
    };
    auto batched=[&] {
        std::uint64_t checksum=0;
        for(std::size_t i=0;i<ids.size();i+=rows.size())
        {
            auto count=static_cast<std::uint32_t>(std::min(rows.size(),ids.size()-i));
            require(Forge_GetSnapshot2D(engine,world,ids.data()+i,count,rows.data(),rows.size())==FORGE_OK);
            for(std::uint32_t j=0;j<count;++j)
            {
                const auto& row=rows[j];
                checksum+=static_cast<std::uint64_t>(row.transform.position_x+row.transform.position_y)+row.path_length+
                    (row.path_length?row.path_utf8[row.path_length-1]:0);
            }
        }
        return checksum;
    };
    const auto expected=legacy();
    require(batched()==expected);
    auto timed=[&](auto&& capture) {
        const auto start=std::chrono::steady_clock::now();
        for(std::size_t i=0;i<frames;++i)require(capture()==expected);
        return std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-start).count()/frames;
    };
    std::array<double,trials> old_ms{},new_ms{};
    for(std::size_t i=0;i<trials;++i)
    {
        // Alternate ordering to reduce temperature/frequency bias.
        if(i%2==0){old_ms[i]=timed(legacy);new_ms[i]=timed(batched);}
        else{new_ms[i]=timed(batched);old_ms[i]=timed(legacy);}
    }
    std::sort(old_ms.begin(),old_ms.end());std::sort(new_ms.begin(),new_ms.end());
    std::cout<<(mixed?"50% sprites":"all sprites")<<" | entities "<<entity_count
        <<" | frames/trial "<<frames<<" | trials "<<trials
        <<" | legacy median ms/frame "<<old_ms[trials/2]
        <<" | batch median ms/frame "<<new_ms[trials/2]
        <<" | speedup "<<old_ms[trials/2]/new_ms[trials/2]<<"x\n";
    require(Forge_DestroyWorld(engine,world)==FORGE_OK);
}
}

int main()
{
    try
    {
        // No project files are written; the current directory is only the required host root.
        const auto root=std::filesystem::current_path().u8string();
        ForgeHostConfig config{};config.struct_size=sizeof(config);
        config.project_root_utf8=reinterpret_cast<const char*>(root.data());
        config.project_root_length=static_cast<std::uint32_t>(root.size());
        ForgeEngineHandle engine{};
        require(Forge_Initialize(&config,&engine)==FORGE_OK);
        measure(engine,false);measure(engine,true);
        require(Forge_Shutdown(engine)==FORGE_OK);
        return EXIT_SUCCESS;
    }
    catch(const std::exception& error){std::cerr<<error.what()<<'\n';return EXIT_FAILURE;}
}
