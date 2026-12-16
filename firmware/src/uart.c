/*
 * Module: uart.c
 * Target: ATmega328P
 *
 * Description:
 * Bare-metal USART0 driver with interrupt-driven
 * reception and a circular RX buffer.
 */

#include <avr/io.h>
#include <avr/interrupt.h>
#include <stdint.h>

#include "uart.h"
#include "project_config.h"


/*
 * Baud-rate calculation.
 *
 * Normal asynchronous USART mode:
 *
 * UBRR = F_CPU / (16 * BAUD) - 1
 */
#define UBRR_VALUE \
    ((F_CPU / (16UL * UART_BAUD_RATE)) - 1UL)

/*
 * Buffer size must be a power of two.
 */
#if (UART_RX_BUFFER_SIZE & (UART_RX_BUFFER_SIZE - 1)) != 0
#error "UART RX buffer size must be a power of two"
#endif

/*
 * The ISR updates rx_head.
 * The main loop updates rx_tail.
 */
static volatile uint8_t rx_buffer[UART_RX_BUFFER_SIZE];    // create a receive buffer

static volatile uint8_t rx_head = 0;  // create a head = next write position
static volatile uint8_t rx_tail = 0;  // create a tail = next read position 


// ============================================
// UART INITIALIZATION
// ============================================

void uart_init(void)
{
    // Configure baud rate.
    UBRR0H = (uint8_t)(UBRR_VALUE >> 8);
    UBRR0L = (uint8_t)UBRR_VALUE;

    // Normal asynchronous mode: U2X0 = 0.
    UCSR0A = 0;

    // Enable receiver, transmitter and RX interrupt.
    UCSR0B = (1 << RXEN0) |
             (1 << TXEN0) |
             (1 << RXCIE0);

    // 8 data bits, no parity, 1 stop bit.
    UCSR0C = (1 << UCSZ01) | (1 << UCSZ00);
}


// ============================================
// UART TRANSMISSION
// ============================================

void uart_transmit(uint8_t data)
{
    // Wait until USART data register is empty.
    while (!(UCSR0A & (1 << UDRE0)))
    {
    }

    // Load byte for transmission.  // do transmits data 
    UDR0 = data;
}


void uart_print(const char *text)
{
    while (*text != '\0')
    {
        uart_transmit((uint8_t)*text);
        text++;
    }
}


// ============================================
// UART RECEIVE INTERRUPT              // trigerred when atmega receive one byte - receive flag set and hence this function stores that
//                                        received byte into rc_buffer
// ============================================

ISR(USART_RX_vect)
{
    /*
     * Read status before UDR0 so receive error flags
     * correspond to this received byte.
     */
    uint8_t status = UCSR0A;

    // Read the received byte.
    uint8_t received_data = UDR0;

    /*
     * Discard bytes with framing, overrun or parity errors.
     */
    if (status & ((1 << FE0) | (1 << DOR0) | (1 << UPE0)))
    {
        return;
    }

    /*
     * Calculate next head position.
     * The bit mask makes the index wrap from 63 to 0.
     */
    uint8_t next_head =
        (rx_head + 1U) & (UART_RX_BUFFER_SIZE - 1U);

    /*
     * If next_head equals rx_tail, buffer is full.
     *
     * Discard the newest byte rather than overwriting
     * unread data.
     */
    if (next_head == rx_tail)
    {
        return;
    }

    // Store received byte.
    rx_buffer[rx_head] = received_data;

    // Publish the new head position.
    rx_head = next_head;
}


// ============================================
// UART RECEIVE BUFFER INTERFACE
// ============================================

uint8_t uart_receive_byte(uint8_t *data)
{
    /*
     * Empty condition: return 0 as 
     * head and tail point to the same position.
     */
    if (rx_head == rx_tail)
    {
        return 0;
    }

    // Read the oldest available byte.
    *data = rx_buffer[rx_tail];

    // Advance tail with circular wrapping. // move tail to the next position in buffer 
    rx_tail =
        (rx_tail + 1U) & (UART_RX_BUFFER_SIZE - 1U);

    return 1;
}