/*
 * Module: uart.h
 */

#ifndef UART_H
#define UART_H

#include <stdint.h>

// Initialize USART0.
void uart_init(void);

// Transmit one byte.
void uart_transmit(uint8_t data);

// Transmit a null-terminated string.
void uart_print(const char *text);

// Read one received byte.
// Returns 1 if a byte is available, otherwise 0.
uint8_t uart_receive_byte(uint8_t *data);

#endif