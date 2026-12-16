/*
 * Module: command.c
 * Target: ATmega328P
 *
 * Description:
 * Parses acquisition commands received through UART.
 */

#include <stdint.h>

#include "project_config.h"
#include "command.h"
#include "uart.h"


// ============================================
// COMMAND LINE STORAGE
// ============================================

/*
 * Stores a complete command before parsing.
 *
 * This buffer is accessed only by main().
 */
static char command_line[COMMAND_BUFFER_SIZE];

static uint8_t command_length = 0;

static uint8_t command_overflow = 0;


// ============================================
// COMMAND INITIALIZATION
// ============================================

void command_init(void)
{
    command_length = 0;

    command_overflow = 0;
}


// ============================================
// DECIMAL NUMBER PARSER
// ============================================

/*
 * Convert a decimal ASCII number into uint32_t.
 *
 * Example:
 *
 * Input:  "32000"
 * Output: 32000
 *
 * The function checks for numerical overflow.
 *
 * cursor advances to the first non-numeric character.
 */

static uint8_t parse_uint32(
    const char **cursor,
    uint32_t *value)
{
    uint32_t result = 0;

    uint8_t digit_found = 0;


    while (**cursor >= '0' && **cursor <= '9')
    {
        uint8_t digit = (uint8_t)(**cursor - '0');


        /*
         * Check for uint32_t overflow before
         * performing multiplication and addition.
         */
        if (result > (UINT32_MAX - digit) / 10UL)
        {
            return 0;
        }


        result = (result * 10UL) + digit;

        (*cursor)++;

        digit_found = 1;
    }


    /*
     * At least one decimal digit is required.
     */
    if (!digit_found)
    {
        return 0;
    }


    *value = result;

    return 1;
}


// ============================================
// CAPTURE COMMAND PARSER
// ============================================

static command_status_t parse_capture_command(
    const char *line,
    command_request_t *request)
{
    const char *cursor = line;

    uint32_t parsed_sample_count;

    uint32_t parsed_duration;


    /*
     * Expected command prefix:
     *
     * CAPTURE,
     */
    const char prefix[] = "CAPTURE,";

    for (uint8_t i = 0; prefix[i] != '\0'; i++)
    {
        if (cursor[i] != prefix[i])
        {
            return COMMAND_STATUS_UNKNOWN_COMMAND;
        }
    }

    cursor += sizeof(prefix) - 1U;


    // ========================================
    // PARSE SAMPLE COUNT
    // ========================================

    if (!parse_uint32(&cursor, &parsed_sample_count))
    {
        return COMMAND_STATUS_INVALID_FORMAT;
    }


    /*
     * A comma must separate the two parameters.
     */
    if (*cursor != ',')
    {
        return COMMAND_STATUS_INVALID_FORMAT;
    }

    cursor++;


    // ========================================
    // PARSE SCAN DURATION
    // ========================================

    if (!parse_uint32(&cursor, &parsed_duration))
    {
        return COMMAND_STATUS_INVALID_FORMAT;
    }


    /*
     * No additional characters are permitted.
     */
    if (*cursor != '\0')
    {
        return COMMAND_STATUS_INVALID_FORMAT;
    }


    // ========================================
    // VALIDATE PARAMETERS
    // ========================================

    if (parsed_sample_count == 0 ||
        parsed_sample_count > ADC_BUFFER_SIZE ||
        parsed_sample_count > UINT16_MAX ||
        parsed_duration == 0)
    {
        return COMMAND_STATUS_INVALID_ARGUMENT;
    }


    // ========================================
    // PREPARE REQUEST
    // ========================================

    request->sample_count =
        (uint16_t)parsed_sample_count;

    request->scan_duration_us =
        parsed_duration;


    return COMMAND_STATUS_CAPTURE_REQUEST;
}


/*
 * Check whether two strings are identical.
 */
static uint8_t command_matches(
    const char *received,
    const char *expected)
{
    while (*received != '\0' && *expected != '\0')
    {
        if (*received != *expected)
        {
            return 0;
        }

        received++;
        expected++;
    }

    return (*received == '\0' && *expected == '\0');
}


// ============================================
// COMMAND PROCESSING
// ============================================

command_status_t command_process(
    command_request_t *request)
{
    uint8_t received_data;


    if (request == 0)
    {
        return COMMAND_STATUS_INVALID_ARGUMENT;
    }


    /*
     * Read available bytes from UART circular buffer.
     *
     * UART reception is handled independently
     * by USART_RX_vect.
     */
    while (uart_receive_byte(&received_data))
    {
        // ====================================
        // HANDLE COMMAND TERMINATORS
        // ====================================

        if (received_data == '\r' ||
            received_data == '\n')
        {
            /*
             * Ignore empty lines.
             *
             * This also handles the second character
             * of a CRLF sequence.
             */
            if (command_length == 0 && !command_overflow)
            {
                continue;
            }


            /*
             * Reject oversized commands.
             */
            if (command_overflow)
            {
                command_length = 0;

                command_overflow = 0;

                return COMMAND_STATUS_LINE_TOO_LONG;
            }


            /*
             * Terminate the C string.
             */
            command_line[command_length] = '\0';


            /*
             * Parse the complete command.
             */
            command_status_t status;

if (command_matches(command_line, "PACKET"))
{
    status = COMMAND_STATUS_PACKET_REQUEST;
}
else
{
    status = parse_capture_command(command_line, request);
}


            /*
             * Reset parser for the next command.
             */
            command_length = 0;

            command_overflow = 0;


            return status;
        }


        // ====================================
        // HANDLE BUFFER OVERFLOW
        // ====================================

        if (command_overflow)
        {
            continue;
        }


        // ====================================
        // STORE RECEIVED CHARACTER
        // ====================================

        if (command_length < (COMMAND_BUFFER_SIZE - 1U))
        {
            command_line[command_length] =
                (char)received_data;

            command_length++;
        }
        else
        {
            command_overflow = 1;
        }
    }


    /*
     * No complete command is available yet.
     */
    return COMMAND_STATUS_NONE;
}