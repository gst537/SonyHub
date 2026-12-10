cmake_minimum_required(VERSION 3.20)
project(SonyHubWindows LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# Link the CRT statically so SonyHubCore.dll and CLI tools run without a separate VC++ Redistributable.
if(MSVC)
    set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
endif()

get_filename_component(CLIENT_DIR "${CMAKE_CURRENT_SOURCE_DIR}/.." ABSOLUTE)
get_filename_component(TESTS_DIR "${CLIENT_DIR}/tests" ABSOLUTE)

add_library(sony_protocol_core STATIC
    "${CLIENT_DIR}/BluetoothWrapper.cpp"
    "${CLIENT_DIR}/ByteMagic.cpp"
    "${CLIENT_DIR}/CommandSerializer.cpp"
    "${CLIENT_DIR}/Headphones.cpp"
    "${CLIENT_DIR}/TimedMessageQueue.cpp"
)

target_include_directories(sony_protocol_core PUBLIC "${CLIENT_DIR}")

if(MSVC)
    target_compile_options(sony_protocol_core PRIVATE /W4 /EHsc)
    target_compile_definitions(sony_protocol_core PUBLIC NOMINMAX WIN32_LEAN_AND_MEAN _CRT_SECURE_NO_WARNINGS)
else()
    target_compile_options(sony_protocol_core PRIVATE -Wall -Wextra)
endif()

add_library(SonyHubCore SHARED
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore/WindowsBluetoothConnector.cpp"
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore/MockBluetoothConnector.cpp"
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore/SonyHubCoreBridge.cpp"
)

target_include_directories(SonyHubCore PUBLIC
    "${CLIENT_DIR}"
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore"
)
target_compile_definitions(SonyHubCore PRIVATE SONYHUB_CORE_EXPORTS)
target_link_libraries(SonyHubCore PUBLIC sony_protocol_core)

if(WIN32)
    target_link_libraries(SonyHubCore PRIVATE Ws2_32 Bthprops)
endif()

if(MSVC)
    target_compile_options(SonyHubCore PRIVATE /W4 /EHsc)
endif()

add_executable(SonyHubCliSmokeTest
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCliSmokeTest/main.cpp"
)
target_link_libraries(SonyHubCliSmokeTest PRIVATE SonyHubCore)
if(MSVC)
    target_compile_options(SonyHubCliSmokeTest PRIVATE /W4 /EHsc)
endif()

# Ensure SonyHubCore.dll sits right beside executables on Windows.
add_custom_command(TARGET SonyHubCliSmokeTest POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
        $<TARGET_FILE:SonyHubCore>
        $<TARGET_FILE_DIR:SonyHubCliSmokeTest>
)

enable_testing()

add_executable(HeadphonesProtocolTests "${TESTS_DIR}/HeadphonesProtocolTests.cpp")
target_link_libraries(HeadphonesProtocolTests PRIVATE sony_protocol_core)
add_test(NAME HeadphonesProtocolTests COMMAND HeadphonesProtocolTests)

add_executable(ProtocolConformanceTests "${TESTS_DIR}/ProtocolConformanceTests.cpp")
target_link_libraries(ProtocolConformanceTests PRIVATE sony_protocol_core)
add_test(
    NAME ProtocolConformanceTests_XM4_V1
    COMMAND ProtocolConformanceTests "${TESTS_DIR}/conformance/fixtures/xm4_v1_frames.golden"
)
add_test(
    NAME ProtocolConformanceTests_ULT900N_V2
    COMMAND ProtocolConformanceTests "${TESTS_DIR}/conformance/fixtures/ult900n_v2_multipoint.golden"
)

add_executable(MetamorphicProtocolTests "${TESTS_DIR}/MetamorphicProtocolTests.cpp")
target_link_libraries(MetamorphicProtocolTests PRIVATE sony_protocol_core)
add_test(NAME MetamorphicProtocolTests COMMAND MetamorphicProtocolTests)

add_executable(WindowsCoreTests
    "${TESTS_DIR}/WindowsCoreTests.cpp"
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore/WindowsBluetoothConnector.cpp"
    "${CMAKE_CURRENT_SOURCE_DIR}/SonyHubCore/MockBluetoothConnector.cpp"
)
target_link_libraries(WindowsCoreTests PRIVATE SonyHubCore sony_protocol_core)
if(WIN32)
    target_link_libraries(WindowsCoreTests PRIVATE Ws2_32 Bthprops)
endif()
if(MSVC)
    target_compile_options(WindowsCoreTests PRIVATE /W4 /EHsc)
endif()
add_custom_command(TARGET WindowsCoreTests POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_if_different
        $<TARGET_FILE:SonyHubCore>
        $<TARGET_FILE_DIR:WindowsCoreTests>
)
add_test(NAME WindowsCoreTests COMMAND WindowsCoreTests)
